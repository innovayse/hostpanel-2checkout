using System.Net;
using System.Text.Json;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Infrastructure;

/// <summary>
/// The API client on its own: how it authenticates, what it asks for, what it reads and what a failure reveals.
/// </summary>
public sealed class TwoCheckoutApiClientTests
{
    /// <summary>The expected authentication header of a call made at the fixed time of the harness.</summary>
    private const string ExpectedAuthentication =
        "code=\"TESTMERCH\" date=\"2026-11-12 10:20:30\" "
        + "hash=\"d72273c37d3808c97f5632e51a5e90e866b68b6d4c6b5b8219521a5836720f24\" algo=\"sha256\"";

    /// <summary>The US dollar.</summary>
    private static readonly TwoCheckoutCurrency Dollars = TwoCheckoutCurrencies.FromAlpha("USD")
        ?? throw new InvalidOperationException("USD is missing.");

    /// <summary>Builds a client over a fake handler.</summary>
    /// <param name="handler">The fake 2Checkout.</param>
    /// <param name="now">The time the client's clock tells; the harness time when <see langword="null"/>.</param>
    /// <returns>The client.</returns>
    private static TwoCheckoutApiClient Client(FakeHttpMessageHandler handler, DateTimeOffset? now = null)
    {
        return new TwoCheckoutApiClient(
            new HttpClient(handler),
            new TwoCheckoutClientOptions(GatewayHarness.MerchantCode, GatewayHarness.SecretKey),
            new FixedTimeProvider(now ?? GatewayHarness.Now),
            new CapturingLogger<TwoCheckoutApiClient>());
    }

    /// <summary>The search maps every member of an order the plugin reads.</summary>
    [Fact]
    public async Task FindOrders_MapsTheOrders()
    {
        var handler = new FakeHttpMessageHandler();
        var answer = TwoCheckoutSamples.List(TwoCheckoutSamples.Order());
        handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, answer);

        var orders = await Client(handler)
            .FindOrdersAsync(TwoCheckoutSamples.Reference, TwoCheckoutMode.Test, CancellationToken.None);

        var order = Assert.Single(orders);
        var expected = new TwoCheckoutOrder(
            "999001",
            TwoCheckoutSamples.Reference,
            "COMPLETE",
            "TESTMERCH",
            "usd",
            10.50m,
            true);
        Assert.Equal(expected, order);
    }

    /// <summary>
    /// The time in the header is UTC whatever offset the clock has, and the hash is the one of that time.
    /// </summary>
    [Fact]
    public async Task FindOrders_AuthenticationHeaderUsesUtc()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, TwoCheckoutSamples.List());
        var local = new DateTimeOffset(2026, 11, 12, 14, 20, 30, TimeSpan.FromHours(4));

        await Client(handler, local)
            .FindOrdersAsync(TwoCheckoutSamples.Reference, TwoCheckoutMode.Test, CancellationToken.None);

        Assert.Equal(ExpectedAuthentication, handler.Requests.Single().Headers["X-Avangate-Authentication"]);
    }

    /// <summary>The search window is counted back ninety days from the clock, across a year boundary.</summary>
    [Fact]
    public async Task FindOrders_SearchWindowStartsNinetyDaysBack()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, TwoCheckoutSamples.List());
        var now = new DateTimeOffset(2026, 1, 5, 0, 0, 1, TimeSpan.Zero);

        await Client(handler, now)
            .FindOrdersAsync(TwoCheckoutSamples.Reference, TwoCheckoutMode.Live, CancellationToken.None);

        var query = handler.Requests.Single().Query;
        Assert.Contains("StartDate=2025-10-07&", query, StringComparison.Ordinal);
        Assert.Contains("IncludeTestOrders=NO&", query, StringComparison.Ordinal);
    }

    /// <summary>
    /// A failure answer with an HTML page is raised with the status alone, and the page is not repeated.
    /// </summary>
    [Fact]
    public async Task FindOrders_HtmlErrorPage_IsRaisedWithTheStatusOnly()
    {
        var handler = new FakeHttpMessageHandler();
        var page = "<html>proxy page " + GatewayHarness.SecretKey + "</html>";
        handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.BadGateway, page);

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(
            () => Client(handler)
                .FindOrdersAsync(TwoCheckoutSamples.Reference, TwoCheckoutMode.Test, CancellationToken.None));

        Assert.Equal(HttpStatusCode.BadGateway, ex.HttpStatus);
        Assert.Null(ex.ErrorCode);
        Assert.Equal("2Checkout find orders failed: HTTP 502.", ex.Message);
    }

    /// <summary>A refund is one POST of the body, answered true.</summary>
    [Fact]
    public async Task RefundOrder_PostsTheBodyAndAcceptsTrue()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Post, TwoCheckoutSamples.RefundPath("42"), HttpStatusCode.OK, "true");

        await Client(handler).RefundOrderAsync("42", 1050, Dollars, "Other", CancellationToken.None);

        var post = Assert.Single(handler.Requests);
        Assert.Equal(TwoCheckoutSamples.RefundPath("42"), post.Path);
        using var body = JsonDocument.Parse(post.Body);
        Assert.Equal(10.5m, body.RootElement.GetProperty("amount").GetDecimal());
    }

    /// <summary>
    /// An answer that comes from another address, as a followed redirect gives it, is refused unread and typed as such,
    /// whatever its status or body.
    /// </summary>
    /// <param name="status">The status of the answer that was followed.</param>
    /// <param name="address">The address the answer came from.</param>
    [Theory]
    [InlineData(HttpStatusCode.OK, "https://elsewhere.example.test/rest/6.0/orders/")]
    [InlineData(HttpStatusCode.TemporaryRedirect, "https://elsewhere.example.test/rest/6.0/orders/")]
    [InlineData(HttpStatusCode.OK, "http://api.2checkout.com/rest/6.0/orders/")]
    [InlineData(HttpStatusCode.OK, "https://api.2checkout.com.elsewhere.example.test/rest/6.0/orders/")]
    public async Task FindOrders_AnswerFromAnotherAddress_IsRefused(HttpStatusCode status, string address)
    {
        var handler = new FakeHttpMessageHandler();
        var answer = TwoCheckoutSamples.List(TwoCheckoutSamples.Order());
        handler.ReplyFromElsewhere(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, status, new Uri(address), answer);

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(
            () => Client(handler)
                .FindOrdersAsync(TwoCheckoutSamples.Reference, TwoCheckoutMode.Test, CancellationToken.None));

        Assert.Equal(TwoCheckoutFailureKind.UnexpectedAddress, ex.Kind);
        Assert.False(ex.IsDefiniteRefusal);
    }

    /// <summary>A refund answered from another address is not taken for a confirmation.</summary>
    [Fact]
    public async Task RefundOrder_AnswerFromAnotherAddress_IsRefused()
    {
        var handler = new FakeHttpMessageHandler();
        var elsewhere = new Uri("https://elsewhere.example.test/refund");
        handler.ReplyFromElsewhere(
            HttpMethod.Post,
            TwoCheckoutSamples.RefundPath("42"),
            HttpStatusCode.OK,
            elsewhere,
            "true");

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(
            () => Client(handler).RefundOrderAsync("42", 1050, Dollars, "Other", CancellationToken.None));

        Assert.Equal(TwoCheckoutFailureKind.UnexpectedAddress, ex.Kind);
    }

    /// <summary>A connection cut while the body is read is typed as a transport failure.</summary>
    [Fact]
    public async Task FindOrders_ConnectionCutWhileReading_IsATransportFailure()
    {
        var handler = new FakeHttpMessageHandler();
        handler.FailWhileReading(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, new IOException("connection reset"));

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(
            () => Client(handler)
                .FindOrdersAsync(TwoCheckoutSamples.Reference, TwoCheckoutMode.Test, CancellationToken.None));

        Assert.Equal(TwoCheckoutFailureKind.Transport, ex.Kind);
        Assert.DoesNotContain("connection reset", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>The client options describe themselves without the key.</summary>
    [Fact]
    public void Options_ToString_HidesTheKey()
    {
        var text = new TwoCheckoutClientOptions("TESTMERCH", GatewayHarness.SecretKey).ToString();

        Assert.Contains("TESTMERCH", text, StringComparison.Ordinal);
        Assert.Contains("***", text, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.SecretKey, text, StringComparison.Ordinal);
    }

    /// <summary>Options without a merchant code or a key are refused.</summary>
    /// <param name="merchantCode">The merchant code.</param>
    /// <param name="secretKey">The secret key.</param>
    [Theory]
    [InlineData("", "key")]
    [InlineData("CODE", " ")]
    public void Options_BlankPart_Throws(string merchantCode, string secretKey)
    {
        Assert.Throws<ArgumentException>(() => new TwoCheckoutClientOptions(merchantCode, secretKey));
    }
}
