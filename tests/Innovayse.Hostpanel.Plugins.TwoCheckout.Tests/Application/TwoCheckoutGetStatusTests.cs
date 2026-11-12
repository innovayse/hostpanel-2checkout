using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Application;

/// <summary>
/// Reading the status of a payment. A payment is paid only when exactly one complete order checks out: the reference,
/// the merchant, the test or real mode, a known currency and a known positive amount. Everything unclear is pending
/// with a warning, and every transient or unclear failure is raised so the host asks again.
/// </summary>
public sealed class TwoCheckoutGetStatusTests
{
    /// <summary>The query the search of the sample payment in test mode is sent with.</summary>
    private const string TestModeQuery =
        "?ExternalRefNo=hostpanel-INV-1001&IncludeTestOrders=ONLY&StartDate=2026-08-14&Limit=100";

    /// <summary>The expected authentication header of a call made at the fixed time of the harness.</summary>
    private const string ExpectedAuthentication =
        "code=\"TESTMERCH\" date=\"2026-11-12 10:20:30\" "
        + "hash=\"d72273c37d3808c97f5632e51a5e90e866b68b6d4c6b5b8219521a5836720f24\" algo=\"sha256\"";

    /// <summary>Builds a harness whose search answers with a body.</summary>
    /// <param name="body">The body of the search answer.</param>
    /// <param name="status">The status of the search answer.</param>
    /// <param name="mode">The mode setting, or <see langword="null"/> to leave the default.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness Serving(string body, HttpStatusCode status = HttpStatusCode.OK, string? mode = null)
    {
        var overrides = mode is null ? null : new Dictionary<string, string?> { [TwoCheckoutConfigKeys.Mode] = mode };
        var harness = new GatewayHarness(overrides);
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, status, body);
        return harness;
    }

    /// <summary>Reads the status of the sample payment.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The status the host gets.</returns>
    private static Task<GatewayPaymentStatus> StatusAsync(GatewayHarness harness)
    {
        return harness.Gateway.GetStatusAsync(TwoCheckoutSamples.Reference, CancellationToken.None);
    }

    /// <summary>Asserts that a status hands the host no transaction id, no amount and no currency.</summary>
    /// <param name="status">The status.</param>
    /// <param name="state">The state it must have.</param>
    private static void AssertBare(GatewayPaymentStatus status, GatewayPaymentState state)
    {
        Assert.Equal(state, status.State);
        Assert.Null(status.TransactionId);
        Assert.Null(status.AmountMinor);
        Assert.Null(status.Currency);
    }

    /// <summary>Asserts that a warning naming the payment was logged and that nothing logged holds a secret.</summary>
    /// <param name="harness">The harness.</param>
    private static void AssertWarned(GatewayHarness harness)
    {
        Assert.Contains(
            harness.Logger.Entries,
            e => e.Level == LogLevel.Warning
                && e.Message.Contains(TwoCheckoutSamples.Reference, StringComparison.Ordinal));
        AssertNoSecretsLogged(harness);
    }

    /// <summary>Asserts that nothing logged holds the secret word or the secret key.</summary>
    /// <param name="harness">The harness.</param>
    private static void AssertNoSecretsLogged(GatewayHarness harness)
    {
        Assert.DoesNotContain(
            harness.Logger.Entries,
            e => e.Message.Contains(GatewayHarness.SecretWord, StringComparison.Ordinal)
                || e.Message.Contains(GatewayHarness.SecretKey, StringComparison.Ordinal));
    }

    /// <summary>Builds the complete order that fails one check, named by the scenario.</summary>
    /// <param name="scenario">What is wrong with the order.</param>
    /// <returns>The order as JSON.</returns>
    private static string UnusableOrder(UnusableOrderScenario scenario)
    {
        return scenario switch
        {
            UnusableOrderScenario.OtherMerchant => TwoCheckoutSamples.Order(merchant: "OTHERMERCH"),
            UnusableOrderScenario.NoMerchant => TwoCheckoutSamples.Order(merchant: null),
            UnusableOrderScenario.OtherReference => TwoCheckoutSamples.Order(reference: "hostpanel-INV-9999"),
            UnusableOrderScenario.NoReference => TwoCheckoutSamples.Order(reference: null),
            UnusableOrderScenario.NoOrderNumber => TwoCheckoutSamples.Order(refNo: null),
            UnusableOrderScenario.NoTestFlag => TwoCheckoutSamples.Order(testOrder: null),
            UnusableOrderScenario.OtherCurrency => TwoCheckoutSamples.Order(currency: "eur"),
            UnusableOrderScenario.UnknownCurrency => TwoCheckoutSamples.Order(currency: "xxx"),
            UnusableOrderScenario.NoCurrency => TwoCheckoutSamples.Order(currency: null),
            UnusableOrderScenario.NoPrice => TwoCheckoutSamples.Order(price: null),
            UnusableOrderScenario.ZeroPrice => TwoCheckoutSamples.Order(price: "0"),
            UnusableOrderScenario.NegativePrice => TwoCheckoutSamples.Order(price: "-10.50"),
            UnusableOrderScenario.PriceNeedingRounding => TwoCheckoutSamples.Order(price: "10.505"),
            UnusableOrderScenario.PriceTooLarge => TwoCheckoutSamples.Order(price: "99999999999999999999"),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "Unknown scenario."),
        };
    }

    /// <summary>
    /// A complete order that checks out is paid, and the host is told the order number, the amount and the currency to
    /// compare with its invoice.
    /// </summary>
    [Fact]
    public async Task GetStatus_OneCompleteOrderThatChecksOut_IsPaid()
    {
        var harness = Serving(TwoCheckoutSamples.List(TwoCheckoutSamples.Order()));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(TwoCheckoutSamples.RefNo, status.TransactionId);
        Assert.Equal(1050, status.AmountMinor);
        Assert.Equal("840", status.Currency);
        Assert.Equal("COMPLETE", status.RawStatus);
        Assert.DoesNotContain(harness.Logger.Entries, e => e.Level >= LogLevel.Warning);
    }

    /// <summary>
    /// The search is one authenticated GET, scoped to the reference, to test orders in test mode, and to a window of
    /// ninety days.
    /// </summary>
    [Fact]
    public async Task GetStatus_SendsOneAuthenticatedScopedSearch()
    {
        var harness = Serving(TwoCheckoutSamples.List());

        await StatusAsync(harness);

        var request = Assert.Single(harness.Handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("api.2checkout.com", request.Host);
        Assert.Equal(TwoCheckoutSamples.OrdersPath, request.Path);
        Assert.Equal(TestModeQuery, request.Query);
        Assert.Equal("application/json", request.Headers["Accept"]);
        Assert.Equal(ExpectedAuthentication, request.Headers["X-Avangate-Authentication"]);
    }

    /// <summary>In live mode the search asks for real orders only, and a real order is paid.</summary>
    [Fact]
    public async Task GetStatus_LiveMode_AsksForRealOrdersOnly()
    {
        var harness = Serving(TwoCheckoutSamples.List(TwoCheckoutSamples.Order(testOrder: false)), mode: "live");

        var status = await StatusAsync(harness);

        var expectedQuery = "?ExternalRefNo=hostpanel-INV-1001&IncludeTestOrders=NO&StartDate=2026-08-14&Limit=100";
        Assert.Equal(expectedQuery, harness.Handler.Requests.Single().Query);
        Assert.Equal(GatewayPaymentState.Paid, status.State);
    }

    /// <summary>A test order in live mode is never paid: it is pending with a warning.</summary>
    [Fact]
    public async Task GetStatus_TestOrderInLiveMode_IsPendingWithAWarning()
    {
        var harness = Serving(TwoCheckoutSamples.List(TwoCheckoutSamples.Order(testOrder: true)), mode: "live");

        AssertBare(await StatusAsync(harness), GatewayPaymentState.Pending);
        AssertWarned(harness);
    }

    /// <summary>A real order in test mode is never paid either.</summary>
    [Fact]
    public async Task GetStatus_RealOrderInTestMode_IsPendingWithAWarning()
    {
        var harness = Serving(TwoCheckoutSamples.List(TwoCheckoutSamples.Order(testOrder: false)));

        AssertBare(await StatusAsync(harness), GatewayPaymentState.Pending);
        AssertWarned(harness);
    }

    /// <summary>No order yet means the payer has not paid: pending, with nothing to warn about.</summary>
    [Fact]
    public async Task GetStatus_NoOrderYet_IsPendingWithoutAWarning()
    {
        var harness = Serving(TwoCheckoutSamples.List());

        var status = await StatusAsync(harness);

        AssertBare(status, GatewayPaymentState.Pending);
        Assert.Null(status.RawStatus);
        Assert.DoesNotContain(harness.Logger.Entries, e => e.Level >= LogLevel.Warning);
    }

    /// <summary>
    /// An order that is not finished, was refunded, or has a status this plugin does not know is pending, so a new
    /// status never counts as paid.
    /// </summary>
    /// <param name="word">The status word of the order.</param>
    [Theory]
    [InlineData("PENDING")]
    [InlineData("AUTHRECEIVED")]
    [InlineData("REFUND")]
    [InlineData("SOMETHING_NEW")]
    [InlineData("")]
    public async Task GetStatus_OrderNotComplete_IsPending(string word)
    {
        var harness = Serving(TwoCheckoutSamples.List(TwoCheckoutSamples.Order(status: word)));

        var status = await StatusAsync(harness);

        AssertBare(status, GatewayPaymentState.Pending);
        Assert.Equal(word, status.RawStatus);
        Assert.DoesNotContain(harness.Logger.Entries, e => e.Level >= LogLevel.Warning);
    }

    /// <summary>When every order was canceled or reversed the payment will not happen: declined.</summary>
    /// <param name="word">The status word of the orders.</param>
    [Theory]
    [InlineData("CANCELED")]
    [InlineData("REVERSED")]
    public async Task GetStatus_EveryOrderCanceledOrReversed_IsDeclined(string word)
    {
        var harness = Serving(TwoCheckoutSamples.List(
            TwoCheckoutSamples.Order(status: word),
            TwoCheckoutSamples.Order(refNo: "999002", status: word)));

        var status = await StatusAsync(harness);

        AssertBare(status, GatewayPaymentState.Declined);
        Assert.Equal(word, status.RawStatus);
    }

    /// <summary>
    /// A canceled order next to an order that is still pending does not decline the payment: the payer may still pay.
    /// </summary>
    [Fact]
    public async Task GetStatus_CanceledNextToPending_IsPending()
    {
        var harness = Serving(TwoCheckoutSamples.List(
            TwoCheckoutSamples.Order(status: "CANCELED"),
            TwoCheckoutSamples.Order(refNo: "999002", status: "PENDING")));

        AssertBare(await StatusAsync(harness), GatewayPaymentState.Pending);
    }

    /// <summary>An earlier canceled attempt does not hide the complete order that came after it.</summary>
    [Fact]
    public async Task GetStatus_CanceledThenComplete_IsPaid()
    {
        var harness = Serving(TwoCheckoutSamples.List(
            TwoCheckoutSamples.Order(refNo: "999000", status: "CANCELED"),
            TwoCheckoutSamples.Order()));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(TwoCheckoutSamples.RefNo, status.TransactionId);
    }

    /// <summary>
    /// A complete order that fails any one check is not trusted: pending, no transaction id, no amount, and a warning
    /// that names the payment.
    /// </summary>
    /// <param name="scenario">What is wrong with the order.</param>
    [Theory]
    [InlineData(UnusableOrderScenario.OtherMerchant)]
    [InlineData(UnusableOrderScenario.NoMerchant)]
    [InlineData(UnusableOrderScenario.OtherReference)]
    [InlineData(UnusableOrderScenario.NoReference)]
    [InlineData(UnusableOrderScenario.NoOrderNumber)]
    [InlineData(UnusableOrderScenario.NoTestFlag)]
    [InlineData(UnusableOrderScenario.OtherCurrency)]
    [InlineData(UnusableOrderScenario.UnknownCurrency)]
    [InlineData(UnusableOrderScenario.NoCurrency)]
    [InlineData(UnusableOrderScenario.NoPrice)]
    [InlineData(UnusableOrderScenario.ZeroPrice)]
    [InlineData(UnusableOrderScenario.NegativePrice)]
    [InlineData(UnusableOrderScenario.PriceNeedingRounding)]
    [InlineData(UnusableOrderScenario.PriceTooLarge)]
    public async Task GetStatus_CompleteOrderThatDoesNotCheckOut_IsPendingWithAWarning(UnusableOrderScenario scenario)
    {
        var harness = Serving(TwoCheckoutSamples.List(UnusableOrder(scenario)));

        var status = await StatusAsync(harness);

        AssertBare(status, GatewayPaymentState.Pending);
        Assert.Equal("COMPLETE", status.RawStatus);
        AssertWarned(harness);
    }

    /// <summary>The price is read as a number even when 2Checkout writes it as a string.</summary>
    [Fact]
    public async Task GetStatus_PriceWrittenAsText_IsStillRead()
    {
        var order = TwoCheckoutSamples.Order(price: "\"10.50\"");
        var harness = Serving(TwoCheckoutSamples.List(order));

        var status = await StatusAsync(harness);

        Assert.Equal(1050, status.AmountMinor);
    }

    /// <summary>
    /// Two complete orders are ambiguous, so the payment stays pending with a warning instead of crediting either.
    /// </summary>
    [Fact]
    public async Task GetStatus_TwoCompleteOrders_IsPendingWithAWarning()
    {
        var harness = Serving(TwoCheckoutSamples.List(
            TwoCheckoutSamples.Order(),
            TwoCheckoutSamples.Order(refNo: "999002")));

        AssertBare(await StatusAsync(harness), GatewayPaymentState.Pending);
        AssertWarned(harness);
    }

    /// <summary>
    /// A good order next to a complete order that does not check out is still ambiguous: pending with a warning.
    /// </summary>
    [Fact]
    public async Task GetStatus_GoodAndBadCompleteOrders_IsPendingWithAWarning()
    {
        var harness = Serving(TwoCheckoutSamples.List(
            TwoCheckoutSamples.Order(),
            TwoCheckoutSamples.Order(refNo: "999002", merchant: "OTHERMERCH")));

        AssertBare(await StatusAsync(harness), GatewayPaymentState.Pending);
        AssertWarned(harness);
    }

    /// <summary>
    /// A failure status is raised, never mapped to a state, so the host asks again: an unknown order is not a declined
    /// one here.
    /// </summary>
    /// <param name="status">The HTTP status 2Checkout answers with.</param>
    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task GetStatus_FailureStatus_IsRaisedWithoutTheBody(HttpStatusCode status)
    {
        var body = TwoCheckoutSamples.Error("INVALID_THING", "leaky-message " + GatewayHarness.SecretKey);
        var harness = Serving(body, status);

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => StatusAsync(harness));

        Assert.Equal(status, ex.HttpStatus);
        Assert.Equal(TwoCheckoutFailureKind.Refused, ex.Kind);
        Assert.Equal("INVALID_THING", ex.ErrorCode);
        Assert.DoesNotContain("leaky-message", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.SecretKey, ex.Message, StringComparison.Ordinal);
        AssertNoSecretsLogged(harness);
    }

    /// <summary>
    /// An error code that is not a plain code of capital letters, digits and underscores is not kept, so a secret or a
    /// sentence in it can never reach a message or a log.
    /// </summary>
    /// <param name="code">The error code in the body of the failure.</param>
    [Theory]
    [InlineData(GatewayHarness.SecretKey)]
    [InlineData("invalid thing")]
    [InlineData("INVALID-THING")]
    public async Task GetStatus_ErrorCodeThatIsNotAPlainCode_IsNotKept(string code)
    {
        var harness = Serving(TwoCheckoutSamples.Error(code, "message"), HttpStatusCode.BadRequest);

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => StatusAsync(harness));

        Assert.Null(ex.ErrorCode);
        Assert.DoesNotContain(code, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(harness.Logger.Entries, e => e.Message.Contains(code, StringComparison.Ordinal));
    }

    /// <summary>
    /// A broken connection is raised as a transport failure that repeats neither a secret nor its text.
    /// </summary>
    [Fact]
    public async Task GetStatus_BrokenConnection_IsRaisedAsATransportFailure()
    {
        var harness = new GatewayHarness();
        var failure = new HttpRequestException("boom " + GatewayHarness.SecretKey);
        harness.Handler.Fail(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, failure);

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => StatusAsync(harness));

        Assert.Equal(TwoCheckoutFailureKind.Transport, ex.Kind);
        Assert.Null(ex.InnerException);
        Assert.DoesNotContain("boom", ex.ToString(), StringComparison.Ordinal);
        AssertNoSecretsLogged(harness);
    }

    /// <summary>A timeout the caller did not ask for is raised as a transport failure.</summary>
    [Fact]
    public async Task GetStatus_Timeout_IsRaisedAsATransportFailure()
    {
        var harness = new GatewayHarness();
        harness.Handler.Fail(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, new TaskCanceledException("timed out"));

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => StatusAsync(harness));

        Assert.Equal(TwoCheckoutFailureKind.Transport, ex.Kind);
    }

    /// <summary>A cancellation the caller asked for stays a cancellation.</summary>
    [Fact]
    public async Task GetStatus_CallerCancels_StaysACancellation()
    {
        var harness = Serving(TwoCheckoutSamples.List());
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => harness.Gateway.GetStatusAsync(TwoCheckoutSamples.Reference, source.Token));
    }

    /// <summary>
    /// An answer that is not the JSON the search promises is raised as unreadable instead of being taken for the case
    /// of no order.
    /// </summary>
    /// <param name="body">The body of the answer.</param>
    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"Items\":[{\"RefNo\":5}]}")]
    [InlineData("{\"Items\":[{\"NetDiscountedPrice\":\"abc\"}]}")]
    public async Task GetStatus_UnreadableAnswer_IsRaised(string body)
    {
        var harness = Serving(body);

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => StatusAsync(harness));

        Assert.Equal(TwoCheckoutFailureKind.UnreadableAnswer, ex.Kind);
    }

    /// <summary>An answer larger than the cap is not read and is raised as unreadable.</summary>
    [Fact]
    public async Task GetStatus_AnswerOverTheCap_IsRaisedAsUnreadable()
    {
        var harness = Serving(new string('x', TwoCheckoutApiClient.MaxResponseBytes + 1));

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => StatusAsync(harness));

        Assert.Equal(TwoCheckoutFailureKind.UnreadableAnswer, ex.Kind);
    }

    /// <summary>A failure answer larger than the cap is raised with its status and no code.</summary>
    [Fact]
    public async Task GetStatus_FailureAnswerOverTheCap_IsRaisedWithTheStatusOnly()
    {
        var harness = Serving(new string('x', TwoCheckoutApiClient.MaxResponseBytes + 1), HttpStatusCode.BadGateway);

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => StatusAsync(harness));

        Assert.Equal(TwoCheckoutFailureKind.Refused, ex.Kind);
        Assert.Equal(HttpStatusCode.BadGateway, ex.HttpStatus);
        Assert.Null(ex.ErrorCode);
    }

    /// <summary>
    /// A search that reports more orders than it lists is raised, because a complete order could be on a page that was
    /// not read.
    /// </summary>
    [Fact]
    public async Task GetStatus_IncompleteList_IsRaised()
    {
        var order = TwoCheckoutSamples.Order(status: "CANCELED");
        var harness = Serving(TwoCheckoutSamples.ListReporting(TwoCheckoutEndpoints.OrdersPerPage + 1, order));

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => StatusAsync(harness));

        Assert.Equal(TwoCheckoutFailureKind.IncompleteOrderList, ex.Kind);
    }

    /// <summary>
    /// A full page that says nothing about its total is raised as incomplete too, because more orders may follow it.
    /// </summary>
    [Fact]
    public async Task GetStatus_FullPageWithoutPagination_IsRaised()
    {
        var order = TwoCheckoutSamples.Order(status: "CANCELED");
        var orders = Enumerable.Repeat(order, TwoCheckoutEndpoints.OrdersPerPage).ToArray();
        var harness = Serving(TwoCheckoutSamples.ListWithoutPagination(orders));

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => StatusAsync(harness));

        Assert.Equal(TwoCheckoutFailureKind.IncompleteOrderList, ex.Kind);
    }

    /// <summary>A page that is not full and says nothing about its total is complete and is read.</summary>
    [Fact]
    public async Task GetStatus_PartialPageWithoutPagination_IsRead()
    {
        var harness = Serving(TwoCheckoutSamples.ListWithoutPagination(TwoCheckoutSamples.Order()));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
    }

    /// <summary>A blank payment id is refused before any call.</summary>
    /// <param name="id">The id as given.</param>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task GetStatus_BlankId_Throws(string id)
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentException>(() => harness.Gateway.GetStatusAsync(id, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>The reference is escaped in the query, so an id cannot add a parameter to the search.</summary>
    [Fact]
    public async Task GetStatus_IdWithQueryCharacters_IsEscaped()
    {
        var harness = Serving(TwoCheckoutSamples.List());

        await harness.Gateway.GetStatusAsync("a&IncludeTestOrders=NO#b", CancellationToken.None);

        var query = harness.Handler.Requests.Single().Query;
        Assert.Contains("ExternalRefNo=a%26IncludeTestOrders%3DNO%23b&", query, StringComparison.Ordinal);
        Assert.Equal(1, query.Split("IncludeTestOrders=", StringSplitOptions.None).Length - 1);
    }
}
