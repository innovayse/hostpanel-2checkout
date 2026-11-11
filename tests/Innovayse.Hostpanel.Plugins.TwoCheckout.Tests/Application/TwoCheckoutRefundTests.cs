using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Application;

/// <summary>
/// Refunding a completed order. 2Checkout has no idempotency key and does not report a refunded total, so the host's
/// refund id is recorded in the plugin's store before the call and after it. A retry never refunds twice, an unclear
/// earlier attempt is raised without sending anything until an administrator releases it, and a store that cannot be
/// written sends nothing.
/// </summary>
public sealed class TwoCheckoutRefundTests
{
    /// <summary>The refund id the tests use.</summary>
    private const string RefundId = "refund-1";

    /// <summary>The reference a refund under <see cref="RefundId"/> of the sample order gets.</summary>
    private const string RefundReference = "999001-refund-1";

    /// <summary>The path of the refund of the sample order.</summary>
    private static readonly string RefundPath = TwoCheckoutSamples.RefundPath(TwoCheckoutSamples.RefNo);

    /// <summary>The store key of <see cref="RefundId"/>.</summary>
    private static readonly string StoreKey = TwoCheckoutRefundJournal.KeyFor(RefundId);

    /// <summary>Gets the answers of the orders search for which a refund must not be made.</summary>
    public static TheoryData<string> NotRefundable => new()
    {
        TwoCheckoutSamples.List(TwoCheckoutSamples.Order(status: "PENDING")),
        TwoCheckoutSamples.List(TwoCheckoutSamples.Order(status: "REFUND")),
        TwoCheckoutSamples.List(),
        TwoCheckoutSamples.List(TwoCheckoutSamples.Order(merchant: "OTHERMERCH")),
        TwoCheckoutSamples.List(TwoCheckoutSamples.Order(testOrder: false)),
        TwoCheckoutSamples.List(TwoCheckoutSamples.Order(price: "10.505")),
        TwoCheckoutSamples.List(TwoCheckoutSamples.Order(), TwoCheckoutSamples.Order(refNo: "999002")),
    };

    /// <summary>Builds a harness whose payment has one complete order and whose refund is confirmed.</summary>
    /// <param name="overrides">Settings to replace.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness Paid(IReadOnlyDictionary<string, string?>? overrides = null)
    {
        var harness = new GatewayHarness(overrides);
        var orders = TwoCheckoutSamples.List(TwoCheckoutSamples.Order());
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, orders);
        harness.Handler.Reply(HttpMethod.Post, RefundPath, HttpStatusCode.OK, "true");
        return harness;
    }

    /// <summary>Builds a harness whose payment has one complete order and whose refund call answers as given.</summary>
    /// <param name="status">The status the refund call answers with.</param>
    /// <param name="body">The body the refund call answers with.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness Answering(HttpStatusCode status, string body)
    {
        var harness = new GatewayHarness();
        var orders = TwoCheckoutSamples.List(TwoCheckoutSamples.Order());
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, orders);
        harness.Handler.Reply(HttpMethod.Post, RefundPath, status, body);
        return harness;
    }

    /// <summary>Builds the host's refund instruction.</summary>
    /// <param name="refundId">The stable refund id.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <returns>The instruction.</returns>
    private static RefundInstruction Instruction(string refundId = RefundId, long amountMinor = 525)
    {
        return new RefundInstruction(TwoCheckoutSamples.Reference, amountMinor, refundId, 0);
    }

    /// <summary>Asks the gateway for the refund of the sample payment.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="instruction">The instruction; the default one when <see langword="null"/>.</param>
    /// <returns>The reference of the refund.</returns>
    private static Task<string> RefundAsync(GatewayHarness harness, RefundInstruction? instruction = null)
    {
        return harness.Gateway.RefundAsync(instruction ?? Instruction(), CancellationToken.None);
    }

    /// <summary>
    /// A refund of a complete order is one POST of the amount in whole units, a comment and a reason, and answers a
    /// reference that names the order and the refund id.
    /// </summary>
    [Fact]
    public async Task Refund_CompleteOrder_PostsTheRefundAndAnswersAReference()
    {
        var harness = Paid();

        var reference = await RefundAsync(harness);

        Assert.Equal(RefundReference, reference);
        var post = Assert.Single(harness.Handler.Requests, r => r.Method == HttpMethod.Post);
        Assert.Equal("api.2checkout.com", post.Host);
        Assert.Equal(RefundPath, post.Path);
        Assert.Equal("application/json", post.Headers["Content-Type"].Split(';')[0]);
        Assert.StartsWith(
            "code=\"TESTMERCH\" date=\"2026-11-12 10:20:30\" hash=\"",
            post.Headers["X-Avangate-Authentication"],
            StringComparison.Ordinal);
        using var body = JsonDocument.Parse(post.Body);
        Assert.Equal(5.25m, body.RootElement.GetProperty("amount").GetDecimal());
        Assert.Equal("Refund issued by the merchant", body.RootElement.GetProperty("comment").GetString());
        Assert.Equal("Other", body.RootElement.GetProperty("reason").GetString());
        Assert.Equal(3, body.RootElement.EnumerateObject().Count());
    }

    /// <summary>The refund reason of the settings is the one that is sent.</summary>
    [Fact]
    public async Task Refund_ConfiguredReason_IsSent()
    {
        var overrides = new Dictionary<string, string?>
        {
            [TwoCheckoutConfigKeys.RefundReason] = "  Customer request  ",
        };
        var harness = Paid(overrides);

        await RefundAsync(harness);

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single(r => r.Method == HttpMethod.Post).Body);
        Assert.Equal("Customer request", body.RootElement.GetProperty("reason").GetString());
    }

    /// <summary>The amount of a currency with no decimal places is sent in whole units.</summary>
    [Fact]
    public async Task Refund_Yen_SendsWholeUnits()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [TwoCheckoutConfigKeys.Currency] = "JPY" });
        var orders = TwoCheckoutSamples.List(TwoCheckoutSamples.Order(currency: "jpy", price: "1050"));
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, orders);
        harness.Handler.Reply(HttpMethod.Post, RefundPath, HttpStatusCode.OK, "true");

        await RefundAsync(harness, Instruction(amountMinor: 500));

        using var body = JsonDocument.Parse(harness.Handler.Requests.Single(r => r.Method == HttpMethod.Post).Body);
        Assert.Equal(500m, body.RootElement.GetProperty("amount").GetDecimal());
    }

    /// <summary>The refund is recorded as done after the call, under the hash of the refund id.</summary>
    [Fact]
    public async Task Refund_RecordsTheRefundInTheStore()
    {
        var harness = Paid();

        await RefundAsync(harness);

        var stored = Assert.Single(harness.Store.Values);
        Assert.Equal(StoreKey, stored.Key);
        Assert.Equal(TwoCheckoutRefundJournal.Done(525, RefundReference), stored.Value);
    }

    /// <summary>
    /// The record is already written as started when the refund call is made, so a lost answer leaves a trace.
    /// </summary>
    [Fact]
    public async Task Refund_StartedRecordExistsWhenTheCallIsMade()
    {
        var harness = new GatewayHarness();
        var orders = TwoCheckoutSamples.List(TwoCheckoutSamples.Order());
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, orders);
        harness.Handler.Fail(HttpMethod.Post, RefundPath, new HttpRequestException("connection lost"));

        await Assert.ThrowsAsync<TwoCheckoutApiException>(() => RefundAsync(harness));

        Assert.Equal(TwoCheckoutRefundJournal.Started(525), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// A retry of a refund that is recorded as done answers the same reference and calls nothing, even when the order
    /// is no longer complete.
    /// </summary>
    [Fact]
    public async Task Refund_RetryOfADoneRefund_AnswersTheSameReferenceWithoutAnyCall()
    {
        var harness = new GatewayHarness();
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Done(525, RefundReference);

        var reference = await RefundAsync(harness);

        Assert.Equal(RefundReference, reference);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A second call after a real success refunds nothing again.</summary>
    [Fact]
    public async Task Refund_SecondCallAfterSuccess_RefundsOnce()
    {
        var harness = Paid();

        var first = await RefundAsync(harness);
        var second = await RefundAsync(harness);

        Assert.Equal(first, second);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Get, TwoCheckoutSamples.OrdersPath));
    }

    /// <summary>A refund id that was already used for another amount is refused, never refunded.</summary>
    [Fact]
    public async Task Refund_SameIdOtherAmount_Throws()
    {
        var harness = new GatewayHarness();
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Done(525, RefundReference);

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness, Instruction(amountMinor: 600)));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A refund recorded only as started may have reached 2Checkout, so nothing is sent again, the record stays, and
    /// the refusal names the refund id and the setting that releases it.
    /// </summary>
    [Fact]
    public async Task Refund_StartedRecord_IsNotSentAgain()
    {
        var harness = Paid();
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Started(525);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Contains("not sent again", ex.Message, StringComparison.Ordinal);
        Assert.Contains(RefundId, ex.Message, StringComparison.Ordinal);
        Assert.Contains(TwoCheckoutConfigKeys.RefundReleaseIds, ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
        Assert.Equal(TwoCheckoutRefundJournal.Started(525), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// A started record whose refund id an administrator released is cleared and the refund is sent, and the refund is
    /// then recorded as done like any other.
    /// </summary>
    [Fact]
    public async Task Refund_ReleasedStartedRecord_IsSentAndRecordedAsDone()
    {
        var overrides = new Dictionary<string, string?>
        {
            [TwoCheckoutConfigKeys.RefundReleaseIds] = "refund-0\n" + RefundId + "\nrefund-2",
        };
        var harness = Paid(overrides);
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Started(525);

        var reference = await RefundAsync(harness);

        Assert.Equal(RefundReference, reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(TwoCheckoutRefundJournal.Done(525, RefundReference), harness.Store.Values[StoreKey]);
        Assert.Contains(harness.Logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains(RefundId));
    }

    /// <summary>
    /// A started record is released only for the listed refund id: another id in the list changes nothing.
    /// </summary>
    [Fact]
    public async Task Refund_OtherIdReleased_StartedRecordStaysStuck()
    {
        var overrides = new Dictionary<string, string?>
        {
            [TwoCheckoutConfigKeys.RefundReleaseIds] = "refund-10, refund-2",
        };
        var harness = Paid(overrides);
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Started(525);

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// Releasing an id never reopens a refund that is recorded as done: the record answers its reference
    /// and nothing is sent.
    /// </summary>
    [Fact]
    public async Task Refund_ReleasedIdWithADoneRecord_AnswersTheDoneReference()
    {
        var overrides = new Dictionary<string, string?> { [TwoCheckoutConfigKeys.RefundReleaseIds] = RefundId };
        var harness = Paid(overrides);
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Done(525, RefundReference);

        var reference = await RefundAsync(harness);

        Assert.Equal(RefundReference, reference);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A record the plugin did not write is raised and nothing is sent.</summary>
    [Fact]
    public async Task Refund_UnreadableRecord_Throws()
    {
        var harness = Paid();
        harness.Store.Values[StoreKey] = "garbage";

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A refund that is lost in transit stays recorded as started, and the retry is not sent, so it can
    /// never refund twice.
    /// </summary>
    [Fact]
    public async Task Refund_LostInTransit_IsNeverSentTwice()
    {
        var harness = new GatewayHarness();
        var orders = TwoCheckoutSamples.List(TwoCheckoutSamples.Order());
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, orders);
        harness.Handler.Fail(HttpMethod.Post, RefundPath, new HttpRequestException("boom " + GatewayHarness.SecretKey));

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => RefundAsync(harness));
        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Equal(TwoCheckoutFailureKind.Transport, ex.Kind);
        Assert.DoesNotContain("boom", ex.Message, StringComparison.Ordinal);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.DoesNotContain(
            harness.Logger.Entries,
            e => e.Message.Contains(GatewayHarness.SecretKey, StringComparison.Ordinal));
    }

    /// <summary>
    /// A refund that 2Checkout registered but whose done record cannot be written stays recorded as started, so the
    /// retry is not sent and the refund cannot be made twice.
    /// </summary>
    [Fact]
    public async Task Refund_DoneRecordCannotBeWritten_IsNeverSentTwice()
    {
        var harness = Paid();
        harness.Store.FailWrite(2, new InvalidOperationException("store is down"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));
        harness.Store.FailWrite(0, new InvalidOperationException("store is back"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(TwoCheckoutRefundJournal.Started(525), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// An answer that proves nothing (a timeout, a server error, a throttled call) leaves the refund
    /// recorded as started.
    /// </summary>
    /// <param name="status">The HTTP status 2Checkout answers with.</param>
    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Refund_AnswerThatProvesNothing_KeepsTheStartedRecord(HttpStatusCode status)
    {
        var harness = Answering(status, TwoCheckoutSamples.Error("BUSY", "try later"));

        await Assert.ThrowsAsync<TwoCheckoutApiException>(() => RefundAsync(harness));

        Assert.Equal(TwoCheckoutRefundJournal.Started(525), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// A client error proves 2Checkout did nothing: the record is removed and a retry sends the refund again.
    /// </summary>
    /// <param name="status">The HTTP status 2Checkout answers with.</param>
    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public async Task Refund_ClientError_RemovesTheRecordSoTheRetrySendsAgain(HttpStatusCode status)
    {
        var harness = Answering(status, TwoCheckoutSamples.Error("REFUND_REFUSED", "leaky-message"));
        harness.Handler.Reply(HttpMethod.Post, RefundPath, HttpStatusCode.OK, "true");

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => RefundAsync(harness));

        Assert.Equal("REFUND_REFUSED", ex.ErrorCode);
        Assert.DoesNotContain("leaky-message", ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Store.Values);

        var reference = await RefundAsync(harness);

        Assert.Equal(RefundReference, reference);
        Assert.Equal(2, harness.Handler.Count(HttpMethod.Post, RefundPath));
    }

    /// <summary>
    /// When the store cannot remove the record of a refused refund, the store's failure is raised and the refusal that
    /// made the removal necessary is logged first, so neither is lost.
    /// </summary>
    [Fact]
    public async Task Refund_RecordCannotBeRemovedAfterARefusal_LogsTheRefusal()
    {
        var harness = Answering(HttpStatusCode.BadRequest, TwoCheckoutSamples.Error("REFUND_REFUSED", "refused"));
        harness.Store.RemoveFailure = new InvalidOperationException("store is down");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Equal("store is down", ex.Message);
        Assert.Contains(
            harness.Logger.Entries,
            e => e.Level == LogLevel.Error && e.Message.Contains("HTTP 400 REFUND_REFUSED", StringComparison.Ordinal));
        Assert.Equal(TwoCheckoutRefundJournal.Started(525), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// A refund 2Checkout answers with false was not registered: it is raised and the record is removed.
    /// </summary>
    [Fact]
    public async Task Refund_FalseAnswer_IsRaisedAndTheRecordIsRemoved()
    {
        var harness = Answering(HttpStatusCode.OK, "false");

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => RefundAsync(harness));

        Assert.Equal(TwoCheckoutFailureKind.RefundNotDone, ex.Kind);
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>
    /// An answer that is not a bare true or false is raised as unreadable and the refund stays recorded as started.
    /// </summary>
    /// <param name="body">The body of the answer.</param>
    [Theory]
    [InlineData("")]
    [InlineData("ok")]
    [InlineData("{}")]
    [InlineData("1")]
    public async Task Refund_UnreadableAnswer_KeepsTheStartedRecord(string body)
    {
        var harness = Answering(HttpStatusCode.OK, body);

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => RefundAsync(harness));

        Assert.Equal(TwoCheckoutFailureKind.UnreadableAnswer, ex.Kind);
        Assert.Equal(TwoCheckoutRefundJournal.Started(525), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// A payment whose order is not complete, that has no order, or whose order does not check out is not refunded
    /// and nothing is recorded.
    /// </summary>
    /// <param name="ordersJson">The answer of the orders search.</param>
    [Theory]
    [MemberData(nameof(NotRefundable))]
    public async Task Refund_NoSingleCompleteOrderThatChecksOut_SendsNothing(string ordersJson)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, ordersJson);
        harness.Handler.Reply(HttpMethod.Post, RefundPath, HttpStatusCode.OK, "true");

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>A store that cannot be written sends nothing: the refund is never made without its record.</summary>
    [Fact]
    public async Task Refund_StartedRecordCannotBeWritten_SendsNothing()
    {
        var harness = Paid();
        harness.Store.FailWrite(1, new InvalidOperationException("store is down"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, RefundPath));
    }

    /// <summary>The overload without a refund id cannot be retried safely, so every call is a new refund.</summary>
    [Fact]
    public async Task Refund_WithoutARefundId_EveryCallIsANewRefund()
    {
        var harness = Paid();

        var first = await harness.Gateway.RefundAsync(TwoCheckoutSamples.Reference, 525, CancellationToken.None);
        var second = await harness.Gateway.RefundAsync(TwoCheckoutSamples.Reference, 525, CancellationToken.None);

        Assert.NotEqual(first, second);
        Assert.StartsWith(TwoCheckoutSamples.RefNo + "-", first, StringComparison.Ordinal);
        Assert.Equal(2, harness.Handler.Count(HttpMethod.Post, RefundPath));
    }

    /// <summary>
    /// A blank refund id is refused before any call, because it would share one record with every refund.
    /// </summary>
    /// <param name="refundId">The refund id.</param>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Refund_BlankRefundId_Throws(string refundId)
    {
        var harness = Paid();

        await Assert.ThrowsAsync<ArgumentException>(() => RefundAsync(harness, Instruction(refundId)));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>An amount that is not above zero is refused before any call.</summary>
    /// <param name="amountMinor">The amount in minor units.</param>
    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public async Task Refund_AmountNotPositive_Throws(long amountMinor)
    {
        var harness = Paid();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => RefundAsync(harness, Instruction(amountMinor: amountMinor)));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A blank payment id is refused before any call.</summary>
    [Fact]
    public async Task Refund_BlankPaymentId_Throws()
    {
        var harness = Paid();
        var instruction = new RefundInstruction(" ", 525, RefundId, 0);

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.RefundAsync(instruction, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A missing instruction is refused.</summary>
    [Fact]
    public async Task Refund_NoInstruction_Throws()
    {
        var harness = Paid();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => harness.Gateway.RefundAsync(null!, CancellationToken.None));
    }

    /// <summary>The host calls the instruction overload through the SDK contract, and it records the refund.</summary>
    [Fact]
    public async Task Refund_ThroughTheHostContract_RecordsTheRefund()
    {
        var harness = Paid();
        IPaymentPlugin plugin = harness.Gateway;

        var reference = await plugin.RefundAsync(Instruction(), CancellationToken.None);

        Assert.Equal(RefundReference, reference);
        Assert.Contains(StoreKey, harness.Store.Values.Keys);
    }
}
