using System.Net;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Application;

/// <summary>
/// Refunding a completed order. 2Checkout has no idempotency key and does not report a refunded total, so the host's
/// refund id is recorded in the plugin's store before the call and after it, with the number of the attempt. A retry
/// never refunds twice, an unclear earlier attempt is raised without sending anything until an administrator releases
/// that attempt, a release never applies to a later attempt, and a store that cannot be written sends nothing.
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
        Assert.Equal(TwoCheckoutRefundJournal.Done(525, 1, RefundReference), stored.Value);
    }

    /// <summary>
    /// The done record of a refund never expires, because it is what stops a repeat of the refund id from refunding
    /// again.
    /// </summary>
    [Fact]
    public async Task Refund_DoneRecord_NeverExpires()
    {
        var harness = Paid();

        await RefundAsync(harness);

        Assert.Null(harness.Store.TimesToLive[StoreKey]);
    }

    /// <summary>
    /// A store that is full refuses the started record, and then nothing is sent: the refund fails closed.
    /// </summary>
    [Fact]
    public async Task Refund_StoreIsFull_SendsNothing()
    {
        var harness = Paid();
        harness.Store.IsFull = true;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Contains("plugin store is full", ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>
    /// When another call writes the first record of the refund id between the read and the start, this call finds
    /// the record taken, sends nothing and leaves the other call's record alone.
    /// </summary>
    [Fact]
    public async Task Refund_AnotherCallStartedTheSameRefundId_SendsNothing()
    {
        var harness = Paid();
        harness.Store.BeforeConditionalWrite = () =>
            harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Started(525, 1);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Contains("another call has just started this refund id", ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(TwoCheckoutRefundJournal.Started(525, 1), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// A host whose store has only the plain capabilities still records the refund and answers a repeat from the
    /// record, without a time to live.
    /// </summary>
    [Fact]
    public async Task Refund_APlainStore_RecordsTheRefundAndAnswersARepeat()
    {
        var harness = new GatewayHarness(plainStore: true);
        var orders = TwoCheckoutSamples.List(TwoCheckoutSamples.Order());
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, orders);
        harness.Handler.Reply(HttpMethod.Post, RefundPath, HttpStatusCode.OK, "true");

        var first = await RefundAsync(harness);
        var second = await RefundAsync(harness);

        Assert.Equal(RefundReference, first);
        Assert.Equal(first, second);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(TwoCheckoutRefundJournal.Done(525, 1, RefundReference), harness.Store.Values[StoreKey]);
        Assert.Null(harness.Store.TimesToLive[StoreKey]);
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

        Assert.Equal(TwoCheckoutRefundJournal.Started(525, 1), harness.Store.Values[StoreKey]);
        Assert.Null(harness.Store.TimesToLive[StoreKey]);
    }

    /// <summary>
    /// A retry of a refund that is recorded as done answers the same reference and calls nothing, even when the order
    /// is no longer complete.
    /// </summary>
    [Fact]
    public async Task Refund_RetryOfADoneRefund_AnswersTheSameReferenceWithoutAnyCall()
    {
        var harness = new GatewayHarness();
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Done(525, 1, RefundReference);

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
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Done(525, 1, RefundReference);

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness, Instruction(amountMinor: 600)));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A refund recorded only as started may have reached 2Checkout, so nothing is sent again, the record stays, and
    /// the refusal names the exact entry and the setting that releases that attempt.
    /// </summary>
    [Fact]
    public async Task Refund_StartedRecord_IsNotSentAgain()
    {
        var harness = Paid();
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Started(525, 1);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Contains("not sent again", ex.Message, StringComparison.Ordinal);
        Assert.Contains("'refund-1@1'", ex.Message, StringComparison.Ordinal);
        Assert.Contains(TwoCheckoutConfigKeys.RefundReleaseEntries, ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
        Assert.Equal(TwoCheckoutRefundJournal.Started(525, 1), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// A started record whose attempt an administrator released is sent again as the next attempt, and the refund is
    /// then recorded as done like any other.
    /// </summary>
    [Fact]
    public async Task Refund_ReleasedStartedRecord_IsSentAndRecordedAsDone()
    {
        var overrides = new Dictionary<string, string?>
        {
            [TwoCheckoutConfigKeys.RefundReleaseEntries] = "refund-0@1\n" + RefundId + "@1\nrefund-2@1",
        };
        var harness = Paid(overrides);
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Started(525, 1);

        var reference = await RefundAsync(harness);

        Assert.Equal(RefundReference, reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(TwoCheckoutRefundJournal.Done(525, 2, RefundReference), harness.Store.Values[StoreKey]);
        Assert.Contains(harness.Logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("refund-1@1"));
    }

    /// <summary>
    /// A started record is released only for the listed entry: another id, or another attempt of the same id, in the
    /// list changes nothing.
    /// </summary>
    [Fact]
    public async Task Refund_OtherEntryReleased_StartedRecordStaysStuck()
    {
        var overrides = new Dictionary<string, string?>
        {
            [TwoCheckoutConfigKeys.RefundReleaseEntries] = "refund-10@1, refund-2@1, refund-1@2, refund-1",
        };
        var harness = Paid(overrides);
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Started(525, 1);

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// Releasing an id never reopens a done refund: the record answers its reference and nothing is sent.
    /// </summary>
    [Fact]
    public async Task Refund_ReleasedIdWithADoneRecord_AnswersTheDoneReference()
    {
        var overrides = new Dictionary<string, string?>
        {
            [TwoCheckoutConfigKeys.RefundReleaseEntries] = RefundId + "@1",
        };
        var harness = Paid(overrides);
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Done(525, 1, RefundReference);

        var reference = await RefundAsync(harness);

        Assert.Equal(RefundReference, reference);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// The release of an attempt does not apply to the next one: the attempt that was released is sent, its outcome is
    /// unclear, and the retry is refused although the same entry is still listed.
    /// </summary>
    [Fact]
    public async Task Refund_ReleasedAttemptWithUnclearOutcome_IsNotReleasedAgain()
    {
        var overrides = new Dictionary<string, string?>
        {
            [TwoCheckoutConfigKeys.RefundReleaseEntries] = RefundId + "@1",
        };
        var harness = new GatewayHarness(overrides);
        var orders = TwoCheckoutSamples.List(TwoCheckoutSamples.Order());
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, orders);
        harness.Handler.Fail(HttpMethod.Post, RefundPath, new HttpRequestException("connection lost"));
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Started(525, 1);

        await Assert.ThrowsAsync<TwoCheckoutApiException>(() => RefundAsync(harness));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Contains("'refund-1@2'", ex.Message, StringComparison.Ordinal);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(TwoCheckoutRefundJournal.Started(525, 2), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// A released attempt that 2Checkout registered but whose done record cannot be written is not sent a second time
    /// by the retry, although the entry is still listed.
    /// </summary>
    [Fact]
    public async Task Refund_ReleasedAttemptWhoseDoneRecordCannotBeWritten_IsNotSentTwice()
    {
        var overrides = new Dictionary<string, string?>
        {
            [TwoCheckoutConfigKeys.RefundReleaseEntries] = RefundId + "@1",
        };
        var harness = Paid(overrides);
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Started(525, 1);
        harness.Store.FailWriteNumber(2, new InvalidOperationException("store is down"));

        var first = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));
        harness.Store.RestoreWrites();
        var second = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Equal("store is down", first.Message);
        Assert.Contains("not sent again", second.Message, StringComparison.Ordinal);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(TwoCheckoutRefundJournal.Started(525, 2), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// An entry that names an earlier attempt does not release a later one: the record of the second attempt stays
    /// stuck.
    /// </summary>
    [Fact]
    public async Task Refund_ReleaseOfAnEarlierAttempt_DoesNotApplyToTheNext()
    {
        var overrides = new Dictionary<string, string?>
        {
            [TwoCheckoutConfigKeys.RefundReleaseEntries] = RefundId + "@1",
        };
        var harness = Paid(overrides);
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Started(525, 2);

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A release does not let the refund id be used for another amount: the asked amount is compared with the recorded
    /// one first, and nothing is sent.
    /// </summary>
    [Fact]
    public async Task Refund_ReleasedStartedRecordForAnotherAmount_Throws()
    {
        var overrides = new Dictionary<string, string?>
        {
            [TwoCheckoutConfigKeys.RefundReleaseEntries] = RefundId + "@1",
        };
        var harness = Paid(overrides);
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Started(525, 1);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RefundAsync(harness, Instruction(amountMinor: 600)));

        Assert.Contains("another amount", ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
        Assert.Equal(TwoCheckoutRefundJournal.Started(525, 1), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// A refused attempt sent nothing, so the next attempt may carry another amount and is numbered after it.
    /// </summary>
    [Fact]
    public async Task Refund_AfterARefusedAttempt_SendsTheNextAttempt()
    {
        var harness = Paid();
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Refused(525, 1);

        var reference = await RefundAsync(harness, Instruction(amountMinor: 600));

        Assert.Equal(RefundReference, reference);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(TwoCheckoutRefundJournal.Done(600, 2, RefundReference), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// An entry that released an attempt before it was refused is stale: when the next attempt is unclear, the same
    /// entry does not release it.
    /// </summary>
    [Fact]
    public async Task Refund_StaleReleaseOfARefusedAttempt_DoesNotReleaseTheNext()
    {
        var overrides = new Dictionary<string, string?>
        {
            [TwoCheckoutConfigKeys.RefundReleaseEntries] = RefundId + "@1",
        };
        var harness = new GatewayHarness(overrides);
        var orders = TwoCheckoutSamples.List(TwoCheckoutSamples.Order());
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, orders);
        harness.Handler.Fail(HttpMethod.Post, RefundPath, new HttpRequestException("connection lost"));
        harness.Store.Values[StoreKey] = TwoCheckoutRefundJournal.Refused(525, 1);

        await Assert.ThrowsAsync<TwoCheckoutApiException>(() => RefundAsync(harness));
        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(TwoCheckoutRefundJournal.Started(525, 2), harness.Store.Values[StoreKey]);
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
    /// A refund lost in transit stays recorded as started, and the retry is not sent, so it can never refund twice.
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
        Assert.Null(ex.InnerException);
        Assert.DoesNotContain("boom", ex.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.DoesNotContain(
            harness.Logger.Entries,
            e => e.Message.Contains(GatewayHarness.SecretKey, StringComparison.Ordinal));
    }

    /// <summary>
    /// A refund that 2Checkout registered but whose done record cannot be written stays recorded as started, so the
    /// retry is not sent and the refund cannot be made twice. The first call raises the store's failure and the retry
    /// raises the refusal to send again.
    /// </summary>
    [Fact]
    public async Task Refund_DoneRecordCannotBeWritten_IsNeverSentTwice()
    {
        var harness = Paid();
        harness.Store.FailWriteNumber(2, new InvalidOperationException("store is down"));

        var first = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));
        harness.Store.RestoreWrites();
        var second = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Equal("store is down", first.Message);
        Assert.Contains("not sent again", second.Message, StringComparison.Ordinal);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(TwoCheckoutRefundJournal.Started(525, 1), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// An answer that proves nothing (a timeout, a conflict, a server error, a throttled call) leaves the refund
    /// recorded as started, and the retry is not sent.
    /// </summary>
    /// <param name="status">The HTTP status 2Checkout answers with.</param>
    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Refund_AnswerThatProvesNothing_KeepsTheStartedRecord(HttpStatusCode status)
    {
        var harness = Answering(status, TwoCheckoutSamples.Error("BUSY", "try later"));

        await Assert.ThrowsAsync<TwoCheckoutApiException>(() => RefundAsync(harness));
        var retry = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Contains("not sent again", retry.Message, StringComparison.Ordinal);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(TwoCheckoutRefundJournal.Started(525, 1), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// A client error proves 2Checkout did nothing: the record is marked refused and a retry sends the refund again as
    /// the next attempt.
    /// </summary>
    /// <param name="status">The HTTP status 2Checkout answers with.</param>
    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public async Task Refund_ClientError_MarksTheRecordRefusedSoTheRetrySendsAgain(HttpStatusCode status)
    {
        var harness = Answering(status, TwoCheckoutSamples.Error("REFUND_REFUSED", "leaky-message"));
        harness.Handler.Reply(HttpMethod.Post, RefundPath, HttpStatusCode.OK, "true");

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => RefundAsync(harness));

        Assert.Equal("REFUND_REFUSED", ex.ErrorCode);
        Assert.DoesNotContain("leaky-message", ex.Message, StringComparison.Ordinal);
        Assert.Equal(TwoCheckoutRefundJournal.Refused(525, 1), harness.Store.Values[StoreKey]);
        Assert.Equal(TwoCheckoutRefundRecords.RefusedRetention, harness.Store.TimesToLive[StoreKey]);

        var reference = await RefundAsync(harness);

        Assert.Equal(RefundReference, reference);
        Assert.Equal(2, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(TwoCheckoutRefundJournal.Done(525, 2, RefundReference), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// When the store cannot record the refusal of a refund, the store's failure is raised and the refusal that made
    /// the write necessary is logged first, so neither is lost.
    /// </summary>
    [Fact]
    public async Task Refund_RefusalCannotBeRecorded_LogsTheRefusal()
    {
        var harness = Answering(HttpStatusCode.BadRequest, TwoCheckoutSamples.Error("REFUND_REFUSED", "refused"));
        harness.Store.FailWriteNumber(2, new InvalidOperationException("store is down"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Equal("store is down", ex.Message);
        Assert.Contains(
            harness.Logger.Entries,
            e => e.Level == LogLevel.Error && e.Message.Contains("HTTP 400 REFUND_REFUSED", StringComparison.Ordinal));
        Assert.Equal(TwoCheckoutRefundJournal.Started(525, 1), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// A refund 2Checkout answers with false was not registered: it is raised, the record is marked refused, and the
    /// retry sends the refund again as the next attempt.
    /// </summary>
    [Fact]
    public async Task Refund_FalseAnswer_IsRaisedAndTheRecordIsMarkedRefused()
    {
        var harness = Answering(HttpStatusCode.OK, "false");
        harness.Handler.Reply(HttpMethod.Post, RefundPath, HttpStatusCode.OK, "true");

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => RefundAsync(harness));

        Assert.Equal(TwoCheckoutFailureKind.RefundNotDone, ex.Kind);
        Assert.Equal(TwoCheckoutRefundJournal.Refused(525, 1), harness.Store.Values[StoreKey]);

        var reference = await RefundAsync(harness);

        Assert.Equal(RefundReference, reference);
        Assert.Equal(TwoCheckoutRefundJournal.Done(525, 2, RefundReference), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// An answer from another address proves nothing, so the refund stays recorded as started and the retry is not
    /// sent.
    /// </summary>
    [Fact]
    public async Task Refund_AnswerFromAnotherAddress_KeepsTheStartedRecord()
    {
        var harness = new GatewayHarness();
        var orders = TwoCheckoutSamples.List(TwoCheckoutSamples.Order());
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, orders);
        harness.Handler.ReplyFromElsewhere(
            HttpMethod.Post,
            RefundPath,
            HttpStatusCode.TemporaryRedirect,
            new Uri("https://elsewhere.example.test/refund"),
            "true");

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(() => RefundAsync(harness));
        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Equal(TwoCheckoutFailureKind.UnexpectedAddress, ex.Kind);
        Assert.Equal(1, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Equal(TwoCheckoutRefundJournal.Started(525, 1), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// A cancellation by the caller while the refusal is recorded is passed on as it is: it is the caller's own
    /// decision, not a store fault, so no error is logged, and the record stays started.
    /// </summary>
    [Fact]
    public async Task Refund_CancelledWhileTheRefusalIsRecorded_IsPassedOnWithoutAnErrorLog()
    {
        using var cancellation = new CancellationTokenSource();
        var harness = Answering(HttpStatusCode.BadRequest, TwoCheckoutSamples.Error("REFUND_REFUSED", "refused"));
        harness.Store.FailWriteNumber(2, new OperationCanceledException(), cancellation.Cancel);

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => harness.Gateway.RefundAsync(Instruction(), cancellation.Token));

        Assert.DoesNotContain(harness.Logger.Entries, e => e.Level == LogLevel.Error);
        Assert.Equal(TwoCheckoutRefundJournal.Started(525, 1), harness.Store.Values[StoreKey]);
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
        Assert.Equal(TwoCheckoutRefundJournal.Started(525, 1), harness.Store.Values[StoreKey]);
    }

    /// <summary>
    /// A payment whose order is not complete, that has no order, or whose order does not check out is not refunded and
    /// nothing is recorded.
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
        harness.Store.FailWriteNumber(1, new InvalidOperationException("store is down"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(harness));

        Assert.Equal(0, harness.Handler.Count(HttpMethod.Post, RefundPath));
    }

    /// <summary>
    /// The overload without a refund id cannot be retried safely, so every call is a new refund and nothing is recorded
    /// in the store.
    /// </summary>
    [Fact]
    public async Task Refund_WithoutARefundId_EveryCallIsANewRefund()
    {
        var harness = Paid();

        var first = await harness.Gateway.RefundAsync(TwoCheckoutSamples.Reference, 525, CancellationToken.None);
        var second = await harness.Gateway.RefundAsync(TwoCheckoutSamples.Reference, 525, CancellationToken.None);

        Assert.NotEqual(first, second);
        Assert.StartsWith(TwoCheckoutSamples.RefNo + "-", first, StringComparison.Ordinal);
        Assert.Equal(2, harness.Handler.Count(HttpMethod.Post, RefundPath));
        Assert.Empty(harness.Store.Values);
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
