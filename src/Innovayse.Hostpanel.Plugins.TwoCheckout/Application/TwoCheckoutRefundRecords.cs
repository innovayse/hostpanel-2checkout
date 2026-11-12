using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application;

/// <summary>
/// Reads and writes the refund records of <see cref="TwoCheckoutRefundJournal"/> in the plugin's own store. When
/// the store is an <see cref="IPluginStoreAdvanced"/> the first record of a refund id is written only if none exists,
/// so two refunds with one id cannot both start, and a finished record (done or refused) gets a time to live of
/// <see cref="Retention"/>, so the journal does not grow into the host's key quota. A host without that capability
/// gets plain writes, which is what the plugin did before.
/// </summary>
internal sealed class TwoCheckoutRefundRecords
{
    /// <summary>
    /// How long a finished record is kept: the longest time to live the host allows. A refund id repeated after that
    /// is no longer recognised, so the host must not repeat a refund id that late.
    /// </summary>
    public static readonly TimeSpan Retention = PluginStoreLimits.MaxTimeToLive;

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
    public async Task<bool> StartAsync(string key, string started, bool isFirstAttempt, CancellationToken ct)
    {
        if (isFirstAttempt && _store is IPluginStoreAdvanced advanced)
        {
            return await advanced.SetIfAbsentAsync(key, started, null, ct);
        }

        await _store.SetAsync(key, started, ct);
        return true;
    }

    /// <summary>Writes the record of a finished attempt, with a time to live when the store supports one.</summary>
    /// <param name="key">The store key of the refund.</param>
    /// <param name="finished">The done or refused record to store.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the record is written.</returns>
    public async Task FinishAsync(string key, string finished, CancellationToken ct)
    {
        if (_store is IPluginStoreAdvanced advanced)
        {
            await advanced.SetAsync(key, finished, Retention, ct);
            return;
        }

        await _store.SetAsync(key, finished, ct);
    }
}
