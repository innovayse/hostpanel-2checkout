using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application;

/// <summary>
/// The reference number of the order each paid payment was found under, kept in the plugin's own store. The search of
/// 2Checkout's orders only looks back <c>TwoCheckoutEndpoints.SearchDays</c> days, while the host may ask about or
/// refund a payment much later, so the number is kept when a status read first sees the payment paid and the order is
/// then read by number. The entry only points at the order and is never trusted for its state: the order read through
/// it must pass the same checks as one found by the search.
/// </summary>
internal sealed class TwoCheckoutOrderLedger
{
    /// <summary>The prefix of the store key under which the order of a payment is kept.</summary>
    private const string KeyPrefix = "order:";

    /// <summary>The plugin's own storage.</summary>
    private readonly IPluginStore _store;

    /// <summary>Initializes a new instance of the <see cref="TwoCheckoutOrderLedger"/> class.</summary>
    /// <param name="store">The plugin's own storage.</param>
    public TwoCheckoutOrderLedger(IPluginStore store)
    {
        _store = store;
    }

    /// <summary>Finds the reference number kept for a payment.</summary>
    /// <param name="externalReference">The external reference of the payment, which is the gateway order id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The reference number, or <see langword="null"/> when none is kept or the kept text is not a reference number.
    /// </returns>
    public async Task<string?> FindAsync(string externalReference, CancellationToken ct)
    {
        var kept = await _store.GetAsync(KeyPrefix + externalReference, ct);
        return TwoCheckoutIdentifiers.IsRefNo(kept) ? kept : null;
    }

    /// <summary>Keeps the reference number of the order a payment was found paid under.</summary>
    /// <param name="externalReference">The external reference of the payment.</param>
    /// <param name="refNo">The reference number of the paid order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the number is kept.</returns>
    /// <exception cref="ArgumentException"><paramref name="refNo"/> is not a reference number.</exception>
    public async Task RememberAsync(string externalReference, string refNo, CancellationToken ct)
    {
        if (!TwoCheckoutIdentifiers.IsRefNo(refNo))
        {
            throw new ArgumentException("The reference number is not in a form that can be kept.", nameof(refNo));
        }

        await _store.SetAsync(KeyPrefix + externalReference, refNo, ct);
    }
}
