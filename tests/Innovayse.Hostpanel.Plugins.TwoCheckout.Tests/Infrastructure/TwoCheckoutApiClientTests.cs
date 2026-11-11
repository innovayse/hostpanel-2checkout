using System.Net;
using System.Text.Json;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Infrastructure;

/// <summary>The API client on its own: how it authenticates, what it asks for, what it reads and what a failure reveals.</summary>
public sealed class TwoCheckoutApiClientTests
{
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
        handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, TwoCheckoutSamples.List(null, TwoCheckoutSamples.Order()));

        var orders = await Client(handler).FindOrdersAsync(TwoCheckoutSamples.Reference, TwoCheckoutMode.Test, CancellationToken.None);

        var order = Assert.Single(orders);
        Assert.Equal(new TwoCheckoutOrder("999001", TwoCheckoutSamples.Reference, "COMPLETE", "TESTMERCH", "usd", 10.50m, true), order);
    }

    /// <summary>The time in the header is UTC whatever offset the clock has, and the hash is the one of that time.</summary>
    [Fact]
    public async Task FindOrders_AuthenticationHeaderUsesUtc()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, TwoCheckoutSamples.List());
        var local = new DateTimeOffset(2026, 11, 12, 14, 20, 30, TimeSpan.FromHours(4));

        await Client(handler, local).FindOrdersAsync(TwoCheckoutSamples.Reference, TwoCheckoutMode.Test, CancellationToken.None);

        Assert.Equal(
            "code=\"TESTMERCH\" date=\"2026-11-12 10:20:30\" hash=\"5bb0ece67994ba6861b2ca3600214f630f007ec8d8b24e3e6c86fe78c3700dd4\" algo=\"sha256\"",
            handler.Requests.Single().Headers["X-Avangate-Authentication"]);
    }

    /// <summary>The search window is counted back ninety days from the clock, across a year boundary.</summary>
    [Fact]
    public async Task FindOrders_SearchWindowStartsNinetyDaysBack()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, TwoCheckoutSamples.List());

        await Client(handler, new DateTimeOffset(2026, 1, 5, 0, 0, 1, TimeSpan.Zero))
            .FindOrdersAsync(TwoCheckoutSamples.Reference, TwoCheckoutMode.Live, CancellationToken.None);

        Assert.Contains("StartDate=2025-10-07&", handler.Requests.Single().Query, StringComparison.Ordinal);
        Assert.Contains("IncludeTestOrders=NO&", handler.Requests.Single().Query, StringComparison.Ordinal);
    }

    /// <summary>A failure answer with an HTML page is raised with the status alone, and the page is not repeated.</summary>
    [Fact]
    public async Task FindOrders_HtmlErrorPage_IsRaisedWithTheStatusOnly()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.BadGateway, "<html>proxy page " + GatewayHarness.SecretKey + "</html>");

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(
            () => Client(handler).FindOrdersAsync(TwoCheckoutSamples.Reference, TwoCheckoutMode.Test, CancellationToken.None));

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

    /// <summary>The exception says whether a failure proves that nothing was done: only a client error or a refund that was not registered does.</summary>
    /// <param name="kind">The name of the kind of failure.</param>
    /// <param name="status">The HTTP status, or zero for none.</param>
    /// <param name="expected">Whether the failure is a definite refusal.</param>
    [Theory]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 400, true)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 401, true)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 404, true)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 422, true)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 499, true)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 408, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 429, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 500, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 503, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 302, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.Transport), 0, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.UnreadableAnswer), 0, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.IncompleteOrderList), 0, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.RefundNotDone), 0, true)]
    public void IsDefiniteRefusal_OnlyAProofThatNothingWasDone(string kind, int status, bool expected)
    {
        HttpStatusCode? httpStatus = status == 0 ? null : (HttpStatusCode)status;

        Assert.Equal(expected, new TwoCheckoutApiException(TwoCheckoutOperations.RefundOrder, Enum.Parse<TwoCheckoutFailureKind>(kind), httpStatus).IsDefiniteRefusal);
    }

    /// <summary>The message names the operation, the reason and the code, and nothing else.</summary>
    [Fact]
    public void Message_NamesTheOperationTheReasonAndTheCode()
    {
        var ex = new TwoCheckoutApiException(TwoCheckoutOperations.FindOrders, TwoCheckoutFailureKind.Refused, HttpStatusCode.Forbidden, "FORBIDDEN");

        Assert.Equal("2Checkout find orders failed: HTTP 403 FORBIDDEN.", ex.Message);
        Assert.Equal(TwoCheckoutOperations.FindOrders, ex.Operation);
    }
}
