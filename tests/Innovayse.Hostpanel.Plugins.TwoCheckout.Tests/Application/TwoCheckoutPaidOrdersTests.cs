using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Application;

/// <summary>
/// The reference number of the order of a paid payment, kept in the plugin's store: it is written when a status read
/// first sees the payment paid, and it lets a later status read and a refund reach the order after the search of
/// 2Checkout's orders no longer looks back that far. The order read through it is judged exactly like one the search
/// found.
/// </summary>
public sealed class TwoCheckoutPaidOrdersTests
{
    /// <summary>The key the reference number of the sample payment's order is kept under.</summary>
    private const string LedgerKey = "order:" + TwoCheckoutSamples.Reference;

    /// <summary>The path of the sample order read by its reference number.</summary>
    private const string OrderPath = TwoCheckoutSamples.OrdersPath + TwoCheckoutSamples.RefNo + "/";

    /// <summary>Reads the status of the sample payment.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The status the host gets.</returns>
    private static Task<GatewayPaymentStatus> StatusAsync(GatewayHarness harness)
    {
        return harness.Gateway.GetStatusAsync(TwoCheckoutSamples.Reference, CancellationToken.None);
    }

    /// <summary>Builds a harness whose search finds nothing, as it does for a payment older than the search
    /// reaches.</summary>
    /// <param name="keptRefNo">The reference number already kept for the payment, or <see langword="null"/>.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness WithAnEmptySearch(string? keptRefNo)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, TwoCheckoutSamples.List());
        if (keptRefNo is not null)
        {
            harness.Store.Values[LedgerKey] = keptRefNo;
        }

        return harness;
    }

    /// <summary>A payment the search finds paid has the reference number of its order kept.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_PaidPayment_KeepsTheReferenceNumberOfItsOrder()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            TwoCheckoutSamples.OrdersPath,
            HttpStatusCode.OK,
            TwoCheckoutSamples.List(TwoCheckoutSamples.Order()));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(TwoCheckoutSamples.RefNo, harness.Store.Values[LedgerKey]);
    }

    /// <summary>A payment that is not paid keeps nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_PaymentThatIsNotPaid_KeepsNothing()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            TwoCheckoutSamples.OrdersPath,
            HttpStatusCode.OK,
            TwoCheckoutSamples.List(TwoCheckoutSamples.Order(status: "PENDING")));

        await StatusAsync(harness);

        Assert.Empty(harness.Store.Values);
    }

    /// <summary>A kept number that is already the right one is not written again, so a full store is not
    /// noticed.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_NumberAlreadyKept_IsNotWrittenAgain()
    {
        var harness = new GatewayHarness();
        harness.Store.Values[LedgerKey] = TwoCheckoutSamples.RefNo;
        harness.Store.IsFull = true;
        harness.Handler.Reply(
            HttpMethod.Get,
            TwoCheckoutSamples.OrdersPath,
            HttpStatusCode.OK,
            TwoCheckoutSamples.List(TwoCheckoutSamples.Order()));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.DoesNotContain(
            harness.Logger.Entries, e => e.Message.Contains("was not kept", StringComparison.Ordinal));
    }

    /// <summary>A full store does not stop a paid payment from being reported paid.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_FullStore_StillReportsPaid()
    {
        var harness = new GatewayHarness();
        harness.Store.IsFull = true;
        harness.Handler.Reply(
            HttpMethod.Get,
            TwoCheckoutSamples.OrdersPath,
            HttpStatusCode.OK,
            TwoCheckoutSamples.List(TwoCheckoutSamples.Order()));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Empty(harness.Store.Values);
        Assert.Contains(harness.Logger.Entries, e => e.Message.Contains("was not kept", StringComparison.Ordinal));
    }

    /// <summary>When the search finds no order, the kept order is read by its number and reports the payment
    /// paid.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_SearchFindsNothing_ReadsTheKeptOrder()
    {
        var harness = WithAnEmptySearch(TwoCheckoutSamples.RefNo);
        harness.Handler.Reply(HttpMethod.Get, OrderPath, HttpStatusCode.OK, TwoCheckoutSamples.Order());

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(TwoCheckoutSamples.RefNo, status.TransactionId);
        Assert.Equal(1050, status.AmountMinor);
    }

    /// <summary>When the search finds orders, the kept order is not read.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_SearchFindsAnOrder_DoesNotReadTheKeptOne()
    {
        var harness = new GatewayHarness();
        harness.Store.Values[LedgerKey] = TwoCheckoutSamples.RefNo;
        harness.Handler.Reply(
            HttpMethod.Get,
            TwoCheckoutSamples.OrdersPath,
            HttpStatusCode.OK,
            TwoCheckoutSamples.List(TwoCheckoutSamples.Order(status: "PENDING")));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.DoesNotContain(harness.Handler.Requests, r => r.Path == OrderPath);
    }

    /// <summary>A kept order that 2Checkout no longer knows leaves the payment pending, never paid.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_KeptOrderIsUnknownToTwoCheckout_IsPending()
    {
        var harness = WithAnEmptySearch(TwoCheckoutSamples.RefNo);
        harness.Handler.Reply(
            HttpMethod.Get, OrderPath, HttpStatusCode.NotFound, TwoCheckoutSamples.Error("NOT_FOUND", "no"));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
    }

    /// <summary>
    /// An order read by the kept number that carries another number or another reference is not the payment's order.
    /// </summary>
    /// <param name="refNo">The reference number the answer carries.</param>
    /// <param name="reference">The external reference the answer carries.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("999002", TwoCheckoutSamples.Reference)]
    [InlineData(TwoCheckoutSamples.RefNo, "hostpanel-OTHER")]
    public async Task GetStatusAsync_KeptOrderThatIsAnotherOrder_IsPending(string refNo, string reference)
    {
        var harness = WithAnEmptySearch(TwoCheckoutSamples.RefNo);
        harness.Handler.Reply(
            HttpMethod.Get, OrderPath, HttpStatusCode.OK, TwoCheckoutSamples.Order(refNo: refNo, reference: reference));

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
    }

    /// <summary>A kept order whose amount, currency or mode does not check out is not trusted as paid.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_KeptOrderThatDoesNotCheckOut_IsNotPaid()
    {
        var harness = WithAnEmptySearch(TwoCheckoutSamples.RefNo);
        harness.Handler.Reply(HttpMethod.Get, OrderPath, HttpStatusCode.OK, TwoCheckoutSamples.Order(currency: "eur"));

        var status = await StatusAsync(harness);

        Assert.NotEqual(GatewayPaymentState.Paid, status.State);
    }

    /// <summary>A kept text that is not a reference number is ignored.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_KeptTextThatIsNotANumber_IsIgnored()
    {
        var harness = WithAnEmptySearch("../refund");

        var status = await StatusAsync(harness);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
        Assert.Single(harness.Handler.Requests);
    }

    /// <summary>A refund of a payment older than the search reaches its order through the kept number.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_SearchFindsNothing_RefundsTheKeptOrder()
    {
        var harness = WithAnEmptySearch(TwoCheckoutSamples.RefNo);
        harness.Handler.Reply(HttpMethod.Get, OrderPath, HttpStatusCode.OK, TwoCheckoutSamples.Order());
        harness.Handler.Reply(
            HttpMethod.Post, TwoCheckoutSamples.RefundPath(TwoCheckoutSamples.RefNo), HttpStatusCode.OK, "true");

        var reference = await harness.Gateway.RefundAsync(
            new RefundInstruction(TwoCheckoutSamples.Reference, 525, "refund-1", 0),
            CancellationToken.None);

        Assert.Equal(TwoCheckoutRefundJournal.ReferenceFor(TwoCheckoutSamples.RefNo, "refund-1"), reference);
        Assert.Contains(
            harness.Handler.Requests, r => r.Path == TwoCheckoutSamples.RefundPath(TwoCheckoutSamples.RefNo));
    }

    /// <summary>A refund finds no order when nothing was kept and the search finds nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_NothingKeptAndNothingFound_IsRefused()
    {
        var harness = WithAnEmptySearch(null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Gateway.RefundAsync(
            new RefundInstruction(TwoCheckoutSamples.Reference, 525, "refund-1", 0),
            CancellationToken.None));

        Assert.DoesNotContain(
            harness.Handler.Requests, r => r.Path == TwoCheckoutSamples.RefundPath(TwoCheckoutSamples.RefNo));
    }

    /// <summary>Builds the host's refund instruction for the sample payment.</summary>
    /// <param name="transactionId">The reference number the host recorded, or <see langword="null"/>.</param>
    /// <returns>The instruction.</returns>
    private static RefundInstruction RefundOf(string? transactionId)
    {
        return new RefundInstruction(TwoCheckoutSamples.Reference, 525, "refund-1", 0)
        {
            TransactionId = transactionId,
        };
    }

    /// <summary>
    /// A refund that carries the reference number the host recorded reads that order and refunds it, without the
    /// search of the orders and without the kept number, so the lookback of the search no longer matters.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_InstructionCarriesTheNumber_ReadsTheOrderWithoutTheSearch()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, OrderPath, HttpStatusCode.OK, TwoCheckoutSamples.Order());
        harness.Handler.Reply(
            HttpMethod.Post, TwoCheckoutSamples.RefundPath(TwoCheckoutSamples.RefNo), HttpStatusCode.OK, "true");

        var reference = await harness.Gateway.RefundAsync(RefundOf(TwoCheckoutSamples.RefNo), CancellationToken.None);

        Assert.Equal(TwoCheckoutRefundJournal.ReferenceFor(TwoCheckoutSamples.RefNo, "refund-1"), reference);
        Assert.DoesNotContain(harness.Handler.Requests, r => r.Path == TwoCheckoutSamples.OrdersPath);
        Assert.Contains(
            harness.Handler.Requests, r => r.Path == TwoCheckoutSamples.RefundPath(TwoCheckoutSamples.RefNo));
    }

    /// <summary>
    /// An order read by the number the host recorded is refused when it carries another number or another external
    /// reference, so a wrong transaction id can never send a refund to the order of another payment.
    /// </summary>
    /// <param name="refNo">The reference number the answer carries.</param>
    /// <param name="reference">The external reference the answer carries.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("999002", TwoCheckoutSamples.Reference)]
    [InlineData(TwoCheckoutSamples.RefNo, "hostpanel-OTHER")]
    public async Task RefundAsync_NumberPointsAtAnotherOrder_IsRefusedAndNothingIsRefunded(
        string refNo, string reference)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, OrderPath, HttpStatusCode.OK, TwoCheckoutSamples.Order(refNo: refNo, reference: reference));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(RefundOf(TwoCheckoutSamples.RefNo), CancellationToken.None));

        Assert.DoesNotContain(harness.Handler.Requests, r => r.Path.EndsWith("/refund/", StringComparison.Ordinal));
        Assert.DoesNotContain(harness.Handler.Requests, r => r.Path == TwoCheckoutSamples.OrdersPath);
    }

    /// <summary>An order read by the recorded number that is not complete, or whose amount does not check out, is
    /// not refunded.</summary>
    /// <param name="status">The status of the order the read answers with.</param>
    /// <param name="price">The net price of the order the read answers with.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("PENDING", "10.50")]
    [InlineData("REFUND", "10.50")]
    [InlineData("COMPLETE", "10.505")]
    public async Task RefundAsync_NumberReadsAnOrderThatDoesNotCheckOut_IsRefused(string status, string price)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, OrderPath, HttpStatusCode.OK, TwoCheckoutSamples.Order(status: status, price: price));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(RefundOf(TwoCheckoutSamples.RefNo), CancellationToken.None));

        Assert.DoesNotContain(harness.Handler.Requests, r => r.Path.EndsWith("/refund/", StringComparison.Ordinal));
    }

    /// <summary>A recorded number that 2Checkout does not know is refused; the search is not made instead.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_NumberIsUnknownToTwoCheckout_IsRefusedWithoutTheSearch()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, OrderPath, HttpStatusCode.NotFound, TwoCheckoutSamples.Error("NOT_FOUND", "no"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(RefundOf(TwoCheckoutSamples.RefNo), CancellationToken.None));

        Assert.DoesNotContain(harness.Handler.Requests, r => r.Path == TwoCheckoutSamples.OrdersPath);
    }

    /// <summary>
    /// Without a recorded number, or with a text that is not a reference number, the order is found the way it was
    /// before: by the search of the orders.
    /// </summary>
    /// <param name="transactionId">The transaction id of the instruction.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("../refund")]
    public async Task RefundAsync_NoUsableNumber_FindsTheOrderBySearch(string? transactionId)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            TwoCheckoutSamples.OrdersPath,
            HttpStatusCode.OK,
            TwoCheckoutSamples.List(TwoCheckoutSamples.Order()));
        harness.Handler.Reply(
            HttpMethod.Post, TwoCheckoutSamples.RefundPath(TwoCheckoutSamples.RefNo), HttpStatusCode.OK, "true");

        var reference = await harness.Gateway.RefundAsync(RefundOf(transactionId), CancellationToken.None);

        Assert.Equal(TwoCheckoutRefundJournal.ReferenceFor(TwoCheckoutSamples.RefNo, "refund-1"), reference);
        Assert.Contains(harness.Handler.Requests, r => r.Path == TwoCheckoutSamples.OrdersPath);
        Assert.DoesNotContain(harness.Handler.Requests, r => r.Path == OrderPath);
    }

    /// <summary>A failure while reading the order by the recorded number is raised so the host asks again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task RefundAsync_ReadingTheOrderByNumberFails_IsRaised()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, OrderPath, HttpStatusCode.InternalServerError, TwoCheckoutSamples.Error("ERROR", "x"));

        await Assert.ThrowsAsync<TwoCheckoutApiException>(
            () => harness.Gateway.RefundAsync(RefundOf(TwoCheckoutSamples.RefNo), CancellationToken.None));
    }

    /// <summary>A failure while reading the kept order is raised so the host asks again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ReadingTheKeptOrderFails_IsRaised()
    {
        var harness = WithAnEmptySearch(TwoCheckoutSamples.RefNo);
        harness.Handler.Reply(
            HttpMethod.Get, OrderPath, HttpStatusCode.InternalServerError, TwoCheckoutSamples.Error("ERROR", "x"));

        await Assert.ThrowsAsync<TwoCheckoutApiException>(() => StatusAsync(harness));
    }
}
