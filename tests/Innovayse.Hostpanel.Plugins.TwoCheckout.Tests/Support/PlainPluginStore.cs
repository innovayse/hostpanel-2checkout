using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>
/// The plugin store of a host that lacks the advanced capabilities: it exposes only <see cref="IPluginStore"/>, over a
/// <see cref="FakePluginStore"/> whose values a test can still read.
/// </summary>
internal sealed class PlainPluginStore : IPluginStore
{
    /// <summary>The store every call is forwarded to.</summary>
    private readonly FakePluginStore _inner;

    /// <summary>Initializes a new instance of the <see cref="PlainPluginStore"/> class.</summary>
    /// <param name="inner">The store every call is forwarded to.</param>
    public PlainPluginStore(FakePluginStore inner)
    {
        _inner = inner;
    }

    /// <inheritdoc/>
    public Task<string?> GetAsync(string key, CancellationToken ct)
    {
        return _inner.GetAsync(key, ct);
    }

    /// <inheritdoc/>
    public Task SetAsync(string key, string value, CancellationToken ct)
    {
        return _inner.SetAsync(key, value, ct);
    }

    /// <inheritdoc/>
    public Task<bool> RemoveAsync(string key, CancellationToken ct)
    {
        return _inner.RemoveAsync(key, ct);
    }
}
