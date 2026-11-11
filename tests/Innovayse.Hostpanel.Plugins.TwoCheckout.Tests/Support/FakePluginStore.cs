using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>The host's plugin store, kept in memory. It is a fake of the SDK port, never of the plugin's own code.</summary>
internal sealed class FakePluginStore : IPluginStore
{
    /// <summary>Gets the values kept, by key.</summary>
    public Dictionary<string, string> Values { get; } = new();

    /// <summary>Gets or sets a failure to raise from every write, as a store that is down does; <see langword="null"/> for none.</summary>
    public Exception? WriteFailure { get; set; }

    /// <inheritdoc/>
    public Task<string?> GetAsync(string key, CancellationToken ct)
    {
        return Task.FromResult(Values.TryGetValue(key, out var value) ? value : null);
    }

    /// <inheritdoc/>
    public Task SetAsync(string key, string value, CancellationToken ct)
    {
        if (WriteFailure is not null)
        {
            throw WriteFailure;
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
