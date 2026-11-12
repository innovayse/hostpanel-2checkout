using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>
/// The host's plugin store, kept in memory. It is a fake of the SDK port, never of the plugin's own code. A chosen
/// write can be made to fail, as a store that is down does.
/// </summary>
internal sealed class FakePluginStore : IPluginStore
{
    /// <summary>The number of the write that fails, counted from one, or zero for none.</summary>
    private int _failingWrite;

    /// <summary>The failure the chosen write raises.</summary>
    private Exception? _writeFailure;

    /// <summary>What happens just before the chosen write fails, or <see langword="null"/>.</summary>
    private Action? _beforeFailure;

    /// <summary>How many writes were attempted so far.</summary>
    private int _writes;

    /// <summary>Gets the values kept, by key.</summary>
    public Dictionary<string, string> Values { get; } = new();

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
        _writes++;
        if (_writes == _failingWrite && _writeFailure is not null)
        {
            _beforeFailure?.Invoke();
            throw _writeFailure;
        }

        Values[key] = value;
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<bool> RemoveAsync(string key, CancellationToken ct)
    {
        return Task.FromResult(Values.Remove(key));
    }
}
