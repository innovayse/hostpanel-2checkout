using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application;

/// <summary>
/// The refund flow: finds the order a payment stands on and refunds it, keeping a record of every refund id in the
/// plugin's store. 2Checkout has no idempotency key for a refund and its order does not report what was refunded, so
/// the record is what makes a retry safe: before the call as started, after it as done with the reference of the
/// refund. The entry point only reads the settings and delegates here.
/// </summary>
internal sealed class TwoCheckoutRefunds
{
    /// <summary>The refund records, kept in the plugin's own storage.</summary>
    private readonly TwoCheckoutRefundRecords _records;

    /// <summary>Finds the order a payment stands on.</summary>
    private readonly TwoCheckoutPaidOrders _paidOrders;

    /// <summary>Structured logger; payer data and bodies are never logged.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="TwoCheckoutRefunds"/> class.</summary>
    /// <param name="records">The refund records, kept in the plugin's own storage.</param>
    /// <param name="paidOrders">Finds the order a payment stands on.</param>
    /// <param name="logger">Structured logger.</param>
    public TwoCheckoutRefunds(TwoCheckoutRefundRecords records, TwoCheckoutPaidOrders paidOrders, ILogger logger)
    {
        _records = records;
        _paidOrders = paidOrders;
        _logger = logger;
    }

    /// <summary>
    /// Refunds a completed order without a refund id: every call is a new refund, and nothing is recorded because no
    /// retry could ever find the record.
    /// </summary>
    /// <param name="client">The client of 2Checkout.</param>
    /// <param name="terms">What the refund is made of.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The reference of the refund, which is new on every call.</returns>
    /// <exception cref="InvalidOperationException">
    /// The payment has no single complete order that checks out.
    /// </exception>
    /// <exception cref="TwoCheckoutApiException">
    /// 2Checkout refused the refund or could not be reached, or did not register the refund.
    /// </exception>
    public async Task<string> RefundAsync(ITwoCheckoutApi client, TwoCheckoutRefundTerms terms, CancellationToken ct)
    {
        var paid = await FindRefundableOrderAsync(client, terms, ct);
        await client.RefundOrderAsync(paid.RefNo, terms.AmountMinor, terms.Expectation.Currency, terms.Reason, ct);
        return TwoCheckoutRefundJournal.ReferenceFor(paid.RefNo, TwoCheckoutRefundJournal.NewRefundId());
    }

    /// <summary>
    /// Refunds a completed order under the host's stable refund id. A retry finds the record first. A done record
    /// answers its reference without calling 2Checkout. A started record means the attempt may or may not have reached
    /// 2Checkout, so nothing is sent again and the refund is raised for an administrator to check in the account; the
    /// administrator releases the attempt by listing its entry (<c>refund-id@attempt</c>) in the
    /// <c>refund_release_entries</c> setting, and the next retry sends the refund as the next attempt. The entry names
    /// one attempt, so it can never release a later one.
    /// </summary>
    /// <param name="client">The client of 2Checkout.</param>
    /// <param name="terms">What the refund is made of.</param>
    /// <param name="refundId">The host's stable id of this refund, under which it is recorded.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The reference of the refund; the same one on a repeat under the same refund id.</returns>
    /// <exception cref="InvalidOperationException">
    /// The refund id was used for another amount, an earlier attempt under it may have reached 2Checkout and is not
    /// released, the record kept for it is unreadable, another call has just started it, the store is full, or the
    /// payment has no single complete order that checks out.
    /// </exception>
    /// <exception cref="TwoCheckoutApiException">
    /// 2Checkout refused the refund or could not be reached, or did not register the refund.
    /// </exception>
    public async Task<string> RefundAsync(
        ITwoCheckoutApi client, TwoCheckoutRefundTerms terms, string refundId, CancellationToken ct)
    {
        var key = TwoCheckoutRefundJournal.KeyFor(refundId);
        var attempt = TwoCheckoutRefundJournal.FirstAttempt;
        string? releasedEntry = null;
        if (TwoCheckoutRefundJournal.Read(await _records.ReadAsync(key, ct)) is { } earlier)
        {
            // A refused attempt sent nothing, so any amount may follow it; every other record binds the refund id.
            if (earlier.Progress != TwoCheckoutRefundProgress.Refused)
            {
                if (earlier.AmountMinor != terms.AmountMinor)
                {
                    throw new InvalidOperationException(
                        "2Checkout: this refund id was already used for another amount.");
                }

                if (earlier is { Progress: TwoCheckoutRefundProgress.Done, Reference: { } done })
                {
                    return done;
                }

                releasedEntry = RequireReleased(earlier, refundId, terms.ReleasedEntries);
            }

            attempt = earlier.Attempt + 1;
        }

        var paid = await FindRefundableOrderAsync(client, terms, ct);

        // Written before the call: if the call is made and its answer is lost, a retry must find this record. A later
        // attempt replaces the record of the earlier one in one write, so the store never holds a gap, and the first
        // attempt is written only if no other call has written one for this refund id, so two calls cannot both send.
        var started = TwoCheckoutRefundJournal.Started(terms.AmountMinor, attempt);
        if (!await _records.StartAsync(key, started, attempt == TwoCheckoutRefundJournal.FirstAttempt, ct))
        {
            throw new InvalidOperationException(
                "2Checkout: another call has just started this refund id, so this one is not sent. Repeat the refund "
                + "later.");
        }

        if (releasedEntry is not null)
        {
            _logger.LogWarning(
                "2Checkout refund attempt {Entry} was released by an administrator after an unclear attempt, "
                + "so attempt {Attempt} is sent",
                releasedEntry,
                attempt);
        }

        try
        {
            await client.RefundOrderAsync(
                paid.RefNo, terms.AmountMinor, terms.Expectation.Currency, terms.Reason, ct);
        }
        catch (TwoCheckoutApiException ex) when (ex.IsDefiniteRefusal)
        {
            // 2Checkout proved it did nothing, so the retry may send the refund again, as the next attempt.
            await RecordRefusalAsync(key, terms.AmountMinor, attempt, ex, ct);
            throw;
        }

        var reference = TwoCheckoutRefundJournal.ReferenceFor(paid.RefNo, refundId);
        await _records.DoneAsync(key, TwoCheckoutRefundJournal.Done(terms.AmountMinor, attempt, reference), ct);
        return reference;
    }

    /// <summary>
    /// Lets a started record through only when an administrator released its attempt, so the refund may be sent again;
    /// otherwise names the entry that releases it.
    /// </summary>
    /// <param name="earlier">The started record kept under the refund id.</param>
    /// <param name="refundId">The host's stable refund id.</param>
    /// <param name="releasedEntries">The <c>refund_release_entries</c> setting; may be <see langword="null"/>.</param>
    /// <returns>The entry the administrator listed, which released the attempt of the record.</returns>
    /// <exception cref="InvalidOperationException">
    /// The attempt of the record may have reached 2Checkout and is not released.
    /// </exception>
    private static string RequireReleased(TwoCheckoutRefundEntry earlier, string refundId, string? releasedEntries)
    {
        var entry = TwoCheckoutRefundJournal.ReleaseEntryFor(refundId, earlier.Attempt);
        if (!TwoCheckoutRefundJournal.IsReleased(releasedEntries, refundId, earlier.Attempt))
        {
            throw new InvalidOperationException(
                $"2Checkout: attempt {earlier.Attempt} of refund {refundId} may have reached 2Checkout, so it is not "
                + "sent again. Check the order in the 2Checkout account. When it was not refunded there, add "
                + $"'{entry}' to the '{TwoCheckoutConfigKeys.RefundReleaseEntries}' setting; the entry releases this "
                + "attempt only. When it was refunded there, record the refund in the host as a manual refund.");
        }

        return entry;
    }

    /// <summary>
    /// Finds the one complete order of a payment that checks out, which is the order a refund goes to.
    /// </summary>
    /// <param name="client">The client of 2Checkout.</param>
    /// <param name="terms">What the refund is made of; its reference number, when it has one, reads the order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order.</returns>
    /// <exception cref="InvalidOperationException">
    /// The payment has no single complete order that checks out.
    /// </exception>
    /// <exception cref="TwoCheckoutApiException">2Checkout refused the search or could not be reached.</exception>
    private async Task<TwoCheckoutPaidOrder> FindRefundableOrderAsync(
        ITwoCheckoutApi client, TwoCheckoutRefundTerms terms, CancellationToken ct)
    {
        return await _paidOrders.FindAsync(client, terms.Expectation, terms.RefNo, ct)
            ?? throw new InvalidOperationException(
                "2Checkout: the payment has no single complete order that checks out, so it cannot be refunded.");
    }

    /// <summary>
    /// Records that 2Checkout refused an attempt. When the store cannot be written, the refusal that made the write
    /// necessary would be hidden by the store's failure, so it is logged first.
    /// </summary>
    /// <param name="key">The store key of the refund.</param>
    /// <param name="amountMinor">The amount of the refund, in minor units.</param>
    /// <param name="attempt">The number of the attempt that was refused.</param>
    /// <param name="refusal">The refusal that proved nothing was refunded.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the record is written.</returns>
    private async Task RecordRefusalAsync(
        string key, long amountMinor, int attempt, TwoCheckoutApiException refusal, CancellationToken ct)
    {
        try
        {
            await _records.RefuseAsync(key, TwoCheckoutRefundJournal.Refused(amountMinor, attempt), ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // A cancelled call is the caller's own decision, not a store fault, so it is passed on without this line.
            _logger.LogError(
                "2Checkout refused the refund ({Failure}), but the refusal could not be recorded, "
                + "so a retry is not sent",
                refusal.Message);
            throw;
        }
    }
}
