using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Lifecycle;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Application;

/// <summary>
/// The status the admin's Test Connection reads: it makes a real authenticated call, so wrong credentials never show as
/// healthy, and no detail repeats a secret or a vendor text.
/// </summary>
public sealed class TwoCheckoutConnectionStatusTests
{
    /// <summary>The path of the cheapest authenticated call.</summary>
    private const string ProbePath = TwoCheckoutSamples.OrdersPath;

    /// <summary>Reads the status of a harness through the SDK interface the host uses.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The report.</returns>
    private static Task<PluginStatusReport> StatusOfAsync(GatewayHarness harness)
    {
        return ((IPluginStatus)harness.Gateway).GetStatusAsync(CancellationToken.None);
    }

    /// <summary>Builds a harness with one setting replaced.</summary>
    /// <param name="key">The setting key.</param>
    /// <param name="value">The value, or <see langword="null"/> to remove the setting.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness With(string key, string? value)
    {
        return new GatewayHarness(new Dictionary<string, string?> { [key] = value });
    }

    /// <summary>Credentials 2Checkout accepts make the plugin healthy, and the call asks for one order only.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AcceptedCredentials_IsHealthy()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, ProbePath, HttpStatusCode.OK, TwoCheckoutSamples.List());

        var report = await StatusOfAsync(harness);

        Assert.Equal(PluginHealth.Healthy, report.Health);
        var sent = Assert.Single(harness.Handler.Requests);
        Assert.Equal(ProbePath, sent.Path);
        Assert.Contains("Limit=1", sent.Query, StringComparison.Ordinal);
        Assert.Contains("code=\"TESTMERCH\"", sent.Headers["X-Avangate-Authentication"], StringComparison.Ordinal);
    }

    /// <summary>A refused merchant code or key is unavailable, and the detail repeats no secret and no vendor
    /// text.</summary>
    /// <param name="httpStatus">The status 2Checkout answers.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task GetStatusAsync_RefusedCredentials_AreUnavailableWithoutLeaking(int httpStatus)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            ProbePath,
            (HttpStatusCode)httpStatus,
            TwoCheckoutSamples.Error("FORBIDDEN", "bad key " + GatewayHarness.SecretKey));

        var report = await StatusOfAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.DoesNotContain(GatewayHarness.SecretKey, report.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("bad key", report.Detail, StringComparison.Ordinal);
    }

    /// <summary>Any other failure is unavailable too, with the failure of the plugin and no vendor text.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_ServerError_IsUnavailable()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            ProbePath,
            HttpStatusCode.ServiceUnavailable,
            TwoCheckoutSamples.Error("DOWN", "secret text"));

        var report = await StatusOfAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.DoesNotContain("secret text", report.Detail, StringComparison.Ordinal);
    }

    /// <summary>An answer that is not an order list is not taken for accepted credentials.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_AnswerWithoutAnOrderList_IsUnavailable()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(HttpMethod.Get, ProbePath, HttpStatusCode.OK, "{}");

        var report = await StatusOfAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
    }

    /// <summary>A missing buy link secret word makes the plugin degraded: payments can be read but not
    /// started.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_WithoutTheSecretWord_IsDegraded()
    {
        var harness = With(TwoCheckoutConfigKeys.SecretWord, null);
        harness.Handler.Reply(HttpMethod.Get, ProbePath, HttpStatusCode.OK, TwoCheckoutSamples.List());

        var report = await StatusOfAsync(harness);

        Assert.Equal(PluginHealth.Degraded, report.Health);
    }

    /// <summary>A missing or empty setting is unavailable and names the setting, and no call is made.</summary>
    /// <param name="key">The setting to take away.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(TwoCheckoutConfigKeys.MerchantCode)]
    [InlineData(TwoCheckoutConfigKeys.SecretKey)]
    [InlineData(TwoCheckoutConfigKeys.Mode)]
    [InlineData(TwoCheckoutConfigKeys.Currency)]
    public async Task GetStatusAsync_MissingSetting_IsUnavailableWithoutACall(string key)
    {
        var harness = With(key, null);

        var report = await StatusOfAsync(harness);

        Assert.Equal(PluginHealth.Unavailable, report.Health);
        Assert.Contains(key, report.Detail, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }
}
