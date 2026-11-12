using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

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

    /// <summary>
    /// What the transport exceptions of these tests say about the upstream: no failure and no log line may repeat it.
    /// </summary>
    private const string UpstreamDetail = "upstream.example.test:8443";

    /// <summary>
    /// The start of the warning written when a call fails, up to the name of the fault.
    /// </summary>
    private const string UnreachableWarning = "2Checkout find orders failed: ";

    /// <summary>The US dollar.</summary>
    private static readonly TwoCheckoutCurrency Dollars = TwoCheckoutCurrencies.FromAlpha("USD")
        ?? throw new InvalidOperationException("USD is missing.");

    /// <summary>
    /// The longest real wait a test gives a call that the fake clock should already have ended, so a client that waits
    /// on the real clock fails the test instead of passing slowly.
    /// </summary>
    private static readonly TimeSpan RealTimeGuard = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Builds a client over any handler, with the clock and the logger a test wants to control and watch.
    /// </summary>
    /// <param name="handler">The fake 2Checkout.</param>
    /// <param name="time">The clock of the client.</param>
    /// <param name="logger">The logger of the client, which keeps every entry.</param>
    /// <returns>The client.</returns>
    private static TwoCheckoutApiClient ClientOver(
        HttpMessageHandler handler,
        TimeProvider time,
        CapturingLogger<TwoCheckoutApiClient> logger)
    {
        return new TwoCheckoutApiClient(
            new HttpClient(handler),
            new TwoCheckoutClientOptions(GatewayHarness.MerchantCode, GatewayHarness.SecretKey),
            time,
            logger);
    }

    /// <summary>Builds a client over a fake handler.</summary>
    /// <param name="handler">The fake 2Checkout.</param>
    /// <param name="now">The time the client's clock tells; the harness time when <see langword="null"/>.</param>
    /// <returns>The client.</returns>
    private static TwoCheckoutApiClient Client(FakeHttpMessageHandler handler, DateTimeOffset? now = null)
    {
        return ClientOver(
            handler,
            new FixedTimeProvider(now ?? GatewayHarness.Now),
            new CapturingLogger<TwoCheckoutApiClient>());
    }

    /// <summary>Searches the orders of the sample reference in test mode, without cancelling.</summary>
    /// <param name="client">The client.</param>
    /// <returns>The task of the search.</returns>
    private static Task<IReadOnlyList<TwoCheckoutOrder>> SearchAsync(TwoCheckoutApiClient client)
    {
        return client.FindOrdersAsync(TwoCheckoutSamples.Reference, TwoCheckoutMode.Test, CancellationToken.None);
    }

    /// <summary>
    /// Checks that a transport failure carries no cause and nothing of the upstream in its text, and that the one
    /// warning the client wrote names no part of the upstream.
    /// </summary>
    /// <param name="ex">The failure the client raised.</param>
    /// <param name="logger">The logger the client wrote to.</param>
    private static void AssertTransportFailureRevealsNothing(
        TwoCheckoutApiException ex,
        CapturingLogger<TwoCheckoutApiClient> logger)
    {
        Assert.Equal(TwoCheckoutFailureKind.Transport, ex.Kind);
        Assert.Null(ex.InnerException);
        Assert.Equal("2Checkout find orders failed: no usable response.", ex.Message);
        Assert.DoesNotContain(UpstreamDetail, ex.ToString(), StringComparison.Ordinal);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.DoesNotContain(UpstreamDetail, entry.Message, StringComparison.Ordinal);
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

    /// <summary>
    /// The client the host gives the plugin does not follow a redirect, so a 3xx answer reaches the plugin as it is and
    /// the authentication header is never sent on to the address it names. The shared contract check proves it for a
    /// client built the way the host builds one.
    /// </summary>
    [Fact]
    public async Task Client_TheHostsHttpClient_DoesNotFollowARedirect()
    {
        await PluginHttpContract.AssertRedirectIsNotFollowedAsync(
            () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }),
            CancellationToken.None);
    }

    /// <summary>
    /// A connection cut while the body is read is typed as a transport failure that keeps neither the cause nor the
    /// text of the cut in the failure or in the log.
    /// </summary>
    [Fact]
    public async Task FindOrders_ConnectionCutWhileReading_IsATransportFailureWithoutTheCause()
    {
        var handler = new FakeHttpMessageHandler();
        var cut = new IOException($"Unable to read data from the transport connection: {UpstreamDetail} reset.");
        handler.FailWhileReading(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, cut);
        var logger = new CapturingLogger<TwoCheckoutApiClient>();

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(
            () => SearchAsync(ClientOver(handler, new FixedTimeProvider(GatewayHarness.Now), logger)));

        AssertTransportFailureRevealsNothing(ex, logger);
        Assert.StartsWith(UnreachableWarning, Assert.Single(logger.Entries).Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A connection that cannot be opened is typed as a transport failure. Neither the exception nor the one it wraps
    /// is kept: the failure and the log name no host and no port, and the log names only the fault.
    /// </summary>
    [Fact]
    public async Task FindOrders_UnreachableHost_IsATransportFailureThatNamesNoHost()
    {
        var handler = new FakeHttpMessageHandler();
        var refused = new HttpRequestException(
            $"No connection could be made because the target machine actively refused it ({UpstreamDetail}).",
            new IOException($"Socket error while connecting to {UpstreamDetail}."));
        handler.Fail(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, refused);
        var logger = new CapturingLogger<TwoCheckoutApiClient>();

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(
            () => SearchAsync(ClientOver(handler, new FixedTimeProvider(GatewayHarness.Now), logger)));

        AssertTransportFailureRevealsNothing(ex, logger);
        Assert.Equal(UnreachableWarning + nameof(PluginHttpFault.Transport), Assert.Single(logger.Entries).Message);
    }

    /// <summary>
    /// A call that nobody answers within 30 seconds on the clock of the client is a transport failure with no cause,
    /// and the limit is measured on that clock, not on the real one.
    /// </summary>
    [Fact]
    public async Task FindOrders_NobodyAnswers_TimesOutAfterThirtySecondsOnTheClientClock()
    {
        var time = new FakeTimeProvider(GatewayHarness.Now);
        var logger = new CapturingLogger<TwoCheckoutApiClient>();
        var call = SearchAsync(ClientOver(new HangingHttpMessageHandler(), time, logger));

        time.Advance(TimeSpan.FromSeconds(29));
        Assert.False(call.IsCompleted);
        time.Advance(TimeSpan.FromSeconds(2));
        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => call.WaitAsync(RealTimeGuard));

        Assert.Equal(TwoCheckoutFailureKind.Transport, ex.Kind);
        Assert.Null(ex.InnerException);
        Assert.Equal("2Checkout find orders failed: no usable response.", ex.Message);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(UnreachableWarning + nameof(PluginHttpFault.TimedOut), entry.Message);
    }

    /// <summary>
    /// An answer that is not JSON is raised as unreadable without the exception of the parser, whose text can echo part
    /// of the answer.
    /// </summary>
    [Fact]
    public async Task FindOrders_AnswerThatIsNotJson_IsUnreadableWithoutTheParserException()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, "not json");

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => SearchAsync(Client(handler)));

        Assert.Equal(TwoCheckoutFailureKind.UnreadableAnswer, ex.Kind);
        Assert.Null(ex.InnerException);
        Assert.DoesNotContain("JsonException", ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("invalid start of a value", ex.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// An answer that announces more than the cap in its length header is refused as unreadable before its body is
    /// read: the body here is a complete list, which would be accepted if the announcement were ignored.
    /// </summary>
    [Fact]
    public async Task FindOrders_AnnouncedLengthOverTheCap_IsRefusedBeforeTheBodyIsRead()
    {
        var handler = new FakeHttpMessageHandler();
        var answer = TwoCheckoutSamples.List(TwoCheckoutSamples.Order());
        var announced = TwoCheckoutApiClient.MaxResponseBytes + 1L;
        handler.ReplyAnnouncing(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, announced, answer);

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => SearchAsync(Client(handler)));

        Assert.Equal(TwoCheckoutFailureKind.UnreadableAnswer, ex.Kind);
    }

    /// <summary>
    /// A failure answer that announces more than the cap is raised with its status alone: its body, which holds an
    /// error code here, is not read.
    /// </summary>
    [Fact]
    public async Task FindOrders_FailureAnnouncingMoreThanTheCap_IsRaisedWithTheStatusOnly()
    {
        var handler = new FakeHttpMessageHandler();
        var error = TwoCheckoutSamples.Error("INVALID_CUSTOMER", "message");
        var announced = TwoCheckoutApiClient.MaxResponseBytes + 1L;
        var status = HttpStatusCode.BadGateway;
        handler.ReplyAnnouncing(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, status, announced, error);

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => SearchAsync(Client(handler)));

        Assert.Equal(TwoCheckoutFailureKind.Refused, ex.Kind);
        Assert.Equal(status, ex.HttpStatus);
        Assert.Null(ex.ErrorCode);
    }

    /// <summary>An answer that announces exactly the cap is read: only more than the cap is refused.</summary>
    [Fact]
    public async Task FindOrders_AnnouncedLengthEqualToTheCap_IsRead()
    {
        var handler = new FakeHttpMessageHandler();
        var answer = TwoCheckoutSamples.List(TwoCheckoutSamples.Order());
        var announced = (long)TwoCheckoutApiClient.MaxResponseBytes;
        handler.ReplyAnnouncing(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, announced, answer);

        var orders = await SearchAsync(Client(handler));

        Assert.Single(orders);
    }

    /// <summary>
    /// A body that announces no length is counted as it arrives and abandoned once it passes the cap, so a server that
    /// leaves the length out cannot make the client read without limit.
    /// </summary>
    [Fact]
    public async Task FindOrders_UnannouncedBodyOverTheCap_IsAbandonedAsUnreadable()
    {
        var handler = new FakeHttpMessageHandler();
        var body = new string('x', TwoCheckoutApiClient.MaxResponseBytes + 1);
        handler.ReplyUnannounced(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, body);

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => SearchAsync(Client(handler)));

        Assert.Equal(TwoCheckoutFailureKind.UnreadableAnswer, ex.Kind);
    }

    /// <summary>A failure body that announces no length and passes the cap is raised with its status alone.</summary>
    [Fact]
    public async Task FindOrders_UnannouncedFailureBodyOverTheCap_IsRaisedWithTheStatusOnly()
    {
        var handler = new FakeHttpMessageHandler();
        var body = new string('x', TwoCheckoutApiClient.MaxResponseBytes + 1);
        handler.ReplyUnannounced(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.BadGateway, body);

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => SearchAsync(Client(handler)));

        Assert.Equal(TwoCheckoutFailureKind.Refused, ex.Kind);
        Assert.Equal(HttpStatusCode.BadGateway, ex.HttpStatus);
        Assert.Null(ex.ErrorCode);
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
