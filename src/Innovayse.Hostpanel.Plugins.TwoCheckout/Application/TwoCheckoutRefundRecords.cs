using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application;

/// <summary>
/// Reads and writes the refund records of <see cref="TwoCheckoutRefundJournal"/> in the plugin's own store. A started
/// and a done record never expire, because a done record is what stops a repeat of the refund id from refunding again.
/// When the store is an <see cref="IPluginStoreAdvanced"/> the first record of a refund id is written only if none
/// exists, so two refunds with one id cannot both start, and a refused record, which proved nothing was refunded, gets
/// a time to live of <see cref="RefusedRetention"/>. A host without that capability gets plain writes.
/// </summary>
internal sealed class TwoCheckoutRefundRecords
{
    /// <summary>
    /// How long a refused record is kept: the longest time to live the host allows. Past it the record is gone, and a
    /// repeat of the refund id starts again as a first attempt, which is safe because a refused attempt sent nothing.
    /// </summary>
    public static readonly TimeSpan RefusedRetention = PluginStoreLimits.MaxTimeToLive;

    /// <summary>The plugin's own storage.</summary>
    private readonly IPluginStore _store;

    /// <summary>Initializes a new instance of the <see cref="TwoCheckoutRefundRecords"/> class.</summary>
    /// <param name="store">The plugin's own storage.</param>
    public TwoCheckoutRefundRecords(IPluginStore store)
    {
        _store = store;
    }

    /// <summary>Reads the record kept under a key.</summary>
    /// <param name="key">The store key of the refund.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The stored text, or <see langword="null"/> when nothing is stored.</returns>
    public Task<string?> ReadAsync(string key, CancellationToken ct)
    {
        return _store.GetAsync(key, ct);
    }

    /// <summary>
    /// Writes the started record of an attempt. It has no time to live: it stands until the attempt finishes or an
    /// administrator releases it. The first attempt of a refund id is written only when no record exists, so of two
    /// calls at the same moment only one starts; a later attempt replaces the record of the one before it.
    /// </summary>
    /// <param name="key">The store key of the refund.</param>
    /// <param name="started">The started record to store.</param>
    /// <param name="isFirstAttempt">Whether this is the first attempt of the refund id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <see langword="true"/> when the record was written; <see langword="false"/> when another call wrote the first
    /// record of this refund id first.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The host refused the record because the store is full, so the refund must not be sent without it.
    /// </exception>
    public async Task<bool> StartAsync(string key, string started, bool isFirstAttempt, CancellationToken ct)
    {
        try
        {
            if (isFirstAttempt && _store is IPluginStoreAdvanced advanced)
            {
                return await advanced.SetIfAbsentAsync(key, started, null, ct);
            }

            await _store.SetAsync(key, started, ct);
            return true;
        }
        catch (PluginStoreQuotaException)
        {
            // Fail closed: a refund is never sent without its record, and a full store cannot hold the record.
            throw new InvalidOperationException(
                "2Checkout: the plugin store is full, so the refund is not sent. Free space in the plugin store and "
                + "repeat the refund.");
        }
    }

    /// <summary>Writes the record of a refund that 2Checkout registered. It never expires.</summary>
    /// <param name="key">The store key of the refund.</param>
    /// <param name="done">The done record to store.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the record is written.</returns>
    public Task DoneAsync(string key, string done, CancellationToken ct)
    {
        return _store.SetAsync(key, done, ct);
    }

    /// <summary>
    /// Writes the record of an attempt that 2Checkout refused, with a time to live when the store supports one.
    /// </summary>
    /// <param name="key">The store key of the refund.</param>
    /// <param name="refused">The refused record to store.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the record is written.</returns>
    public async Task RefuseAsync(string key, string refused, CancellationToken ct)
    {
        if (_store is IPluginStoreAdvanced advanced)
        {
            await advanced.SetAsync(key, refused, RefusedRetention, ct);
            return;
        }

        await _store.SetAsync(key, refused, ct);
    }
}
