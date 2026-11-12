using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>
/// The host's plugin store with the advanced capabilities, kept in memory. It is a fake of the SDK port, never of the
/// plugin's own code. It records the time to live of every write, and a chosen write can be made to fail, as a store
/// that is down does. Every kind of write counts as one write for that purpose.
/// </summary>
internal sealed class FakePluginStore : IPluginStoreAdvanced
{
    /// <summary>The number of the write that fails, counted from one, or zero for none.</summary>
    private int _failingWrite;

    /// <summary>The failure the chosen write raises.</summary>
    private Exception? _writeFailure;

    /// <summary>What happens just before the chosen write fails, or <see langword="null"/>.</summary>
    private Action? _beforeFailure;

    /// <summary>How many writes were attempted so far.</summary>
    private int _writes;

    /// <summary>Gets or sets whether the host refuses a new key because its quota is used up.</summary>
    public bool IsFull { get; set; }

    /// <summary>Gets the values kept, by key.</summary>
    public Dictionary<string, string> Values { get; } = new();

    /// <summary>
    /// Gets the time to live the last write of each key asked for; a key written without one is absent or null.
    /// </summary>
    public Dictionary<string, TimeSpan?> TimesToLive { get; } = new();

    /// <summary>
    /// Gets or sets something that happens just before a conditional write checks the key, such as another call writing
    /// it first; <see langword="null"/> for nothing.
    /// </summary>
    public Action? BeforeConditionalWrite { get; set; }

    /// <summary>
    /// Makes one write fail: the first, the second and so on, counted from the first write of the test.
    /// </summary>
    /// <param name="number">The number of the write that fails, counted from one.</param>
    /// <param name="failure">The failure that write raises.</param>
    /// <param name="beforeFailing">
    /// Something that happens just before the write fails, such as the caller cancelling; <see langword="null"/> for
    /// nothing.
    /// </param>
    public void FailWriteNumber(int number, Exception failure, Action? beforeFailing = null)
    {
        _failingWrite = number;
        _writeFailure = failure;
        _beforeFailure = beforeFailing;
    }

    /// <summary>Makes every later write succeed again, as a store that is back does.</summary>
    public void RestoreWrites()
    {
        _failingWrite = 0;
        _writeFailure = null;
        _beforeFailure = null;
    }

    /// <inheritdoc/>
    public Task<string?> GetAsync(string key, CancellationToken ct)
    {
        return Task.FromResult(Values.TryGetValue(key, out var value) ? value : null);
    }

    /// <inheritdoc/>
    public Task SetAsync(string key, string value, CancellationToken ct)
    {
        Write(key, value, null);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task SetAsync(string key, string value, TimeSpan timeToLive, CancellationToken ct)
    {
        Write(key, value, timeToLive);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<bool> SetIfAbsentAsync(string key, string value, TimeSpan? timeToLive, CancellationToken ct)
    {
        BeforeConditionalWrite?.Invoke();
        if (Values.ContainsKey(key))
        {
            return Task.FromResult(false);
        }

        Write(key, value, timeToLive);
        return Task.FromResult(true);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, int limit, CancellationToken ct)
    {
        IReadOnlyList<string> keys = Values.Keys
            .Where(key => key.StartsWith(prefix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Take(limit)
            .ToList();
        return Task.FromResult(keys);
    }

    /// <inheritdoc/>
    public Task<bool> RemoveAsync(string key, CancellationToken ct)
    {
        return Task.FromResult(Values.Remove(key));
    }

    /// <summary>Counts a write, fails it when it is the chosen one, and keeps the value and its time to live.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    /// <param name="timeToLive">The time to live asked for, or <see langword="null"/> for none.</param>
    private void Write(string key, string value, TimeSpan? timeToLive)
    {
        _writes++;
        if (_writes == _failingWrite && _writeFailure is not null)
        {
            _beforeFailure?.Invoke();
            throw _writeFailure;
        }

        if (IsFull && !Values.ContainsKey(key))
        {
            throw new PluginStoreQuotaException();
        }

        Values[key] = value;
        TimesToLive[key] = timeToLive;
    }
}
