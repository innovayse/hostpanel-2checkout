using Hostpanel.Sdk.Plugins.Host;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>A host API with the payment capability, which records the gateway orders the plugin asked it to read.</summary>
internal sealed class RecordingPaymentHost : FakePluginHost, IPluginHostPaymentApi
{
    /// <summary>Gets the gateway order ids of the requests, in the order they arrived.</summary>
    public List<string> Requested { get; } = [];

    /// <inheritdoc/>
    public Task RequestOrderReadAsync(string gatewayOrderId, CancellationToken ct)
    {
        Requested.Add(gatewayOrderId);
        return Task.CompletedTask;
    }
}
