using System.Net;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Application;

/// <summary>
/// How the gateway reads its settings: defaults, trimming, refusals, and that no refusal repeats a secret.
/// </summary>
public sealed class TwoCheckoutConfigurationTests
{
    /// <summary>Builds a harness with some settings replaced.</summary>
    /// <param name="key">The setting key.</param>
    /// <param name="value">The value, or <see langword="null"/> to remove the setting.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness With(string key, string? value)
    {
        return new GatewayHarness(new Dictionary<string, string?> { [key] = value });
    }

    /// <summary>Starts a payment on a harness, which reads the settings the link needs.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The task that completes when the payment is started.</returns>
    private static async Task StartPaymentAsync(GatewayHarness harness)
    {
        await harness.Gateway.CreatePaymentAsync(TwoCheckoutSamples.Instruction(), CancellationToken.None);
    }

    /// <summary>An empty currency is refused like a wrong one: there is no silent default currency.</summary>
    /// <param name="setting">The setting as saved.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CurrencyCode_NotConfigured_Throws(string? setting)
    {
        var gateway = With(TwoCheckoutConfigKeys.Currency, setting).Gateway;

        var ex = Assert.Throws<InvalidOperationException>(() => gateway.CurrencyCode);

        Assert.Contains(TwoCheckoutConfigKeys.Currency, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>The currency setting is read in any case and without the spaces a pasted value carries.</summary>
    /// <param name="setting">The setting as saved.</param>
    /// <param name="numeric">The numeric code the host expects.</param>
    [Theory]
    [InlineData("eur", "978")]
    [InlineData(" JPY ", "392")]
    [InlineData("GBP", "826")]
    public void CurrencyCode_FollowsTheSetting(string setting, string numeric)
    {
        Assert.Equal(numeric, With(TwoCheckoutConfigKeys.Currency, setting).Gateway.CurrencyCode);
    }

    /// <summary>A currency the plugin does not charge in is refused, naming the currency.</summary>
    [Fact]
    public void CurrencyCode_UnknownCurrency_Throws()
    {
        var gateway = With(TwoCheckoutConfigKeys.Currency, "XXX").Gateway;

        var ex = Assert.Throws<InvalidOperationException>(() => gateway.CurrencyCode);

        Assert.Contains("XXX", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>The host's currency check accepts the configured currency only.</summary>
    [Fact]
    public void AcceptsCurrency_OnlyTheConfiguredCurrency()
    {
        IPaymentPlugin plugin = With(TwoCheckoutConfigKeys.Currency, "EUR").Gateway;

        Assert.True(plugin.AcceptsCurrency("978"));
        Assert.False(plugin.AcceptsCurrency("840"));
    }

    /// <summary>The test mode places test orders, in any case and without the spaces a pasted value carries.</summary>
    /// <param name="mode">The mode as saved.</param>
    [Theory]
    [InlineData("test")]
    [InlineData(" TEST ")]
    public async Task Mode_Test_PlacesTestOrders(string mode)
    {
        var harness = With(TwoCheckoutConfigKeys.Mode, mode);

        var session = await harness.Gateway.CreatePaymentAsync(
            TwoCheckoutSamples.Instruction(),
            CancellationToken.None);

        Assert.Contains("&test=1&", session.RedirectUrl, StringComparison.Ordinal);
    }

    /// <summary>An empty mode is refused like a wrong one, so a half-configured plugin never guesses.</summary>
    /// <param name="mode">The mode as saved.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Mode_Empty_Throws(string? mode)
    {
        var harness = With(TwoCheckoutConfigKeys.Mode, mode);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => StartPaymentAsync(harness));

        Assert.Contains(TwoCheckoutConfigKeys.Mode, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>The live mode places real orders: the link carries no test flag.</summary>
    [Fact]
    public async Task Mode_Live_PlacesRealOrders()
    {
        var gateway = With(TwoCheckoutConfigKeys.Mode, "live").Gateway;

        var session = await gateway.CreatePaymentAsync(TwoCheckoutSamples.Instruction(), CancellationToken.None);

        Assert.DoesNotContain("test=1", session.RedirectUrl, StringComparison.Ordinal);
    }

    /// <summary>
    /// A mode other than test or live is refused, so a typo cannot reach real money, and the refusal names the setting.
    /// </summary>
    [Fact]
    public async Task Mode_Unknown_Throws()
    {
        var harness = With(TwoCheckoutConfigKeys.Mode, "sandbox");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => StartPaymentAsync(harness));

        Assert.Contains(TwoCheckoutConfigKeys.Mode, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A missing merchant code or buy link secret word stops the link from being made and names the setting.
    /// </summary>
    /// <param name="key">The setting that is missing.</param>
    [Theory]
    [InlineData(TwoCheckoutConfigKeys.MerchantCode)]
    [InlineData(TwoCheckoutConfigKeys.SecretWord)]
    public async Task CreatePayment_MissingSetting_Throws(string key)
    {
        var harness = With(key, "  ");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => StartPaymentAsync(harness));

        Assert.Contains(key, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A missing merchant code or secret key stops a status read before any call and names the setting.
    /// </summary>
    /// <param name="key">The setting that is missing.</param>
    [Theory]
    [InlineData(TwoCheckoutConfigKeys.MerchantCode)]
    [InlineData(TwoCheckoutConfigKeys.SecretKey)]
    public async Task GetStatus_MissingSetting_ThrowsBeforeAnyCall(string key)
    {
        var harness = With(key, null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(TwoCheckoutSamples.Reference, CancellationToken.None));

        Assert.Contains(key, ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>A merchant code that could break out of the authentication header is refused before any call.</summary>
    /// <param name="merchantCode">The merchant code as saved.</param>
    [Theory]
    [InlineData("A\"B")]
    [InlineData("A B")]
    [InlineData("A,algo=\"md5")]
    public async Task MerchantCode_NotAPlainWord_Throws(string merchantCode)
    {
        var harness = With(TwoCheckoutConfigKeys.MerchantCode, merchantCode);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(TwoCheckoutSamples.Reference, CancellationToken.None));

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>The spaces a pasted merchant code carries are removed.</summary>
    [Fact]
    public async Task MerchantCode_IsTrimmed()
    {
        var harness = With(TwoCheckoutConfigKeys.MerchantCode, "  TESTMERCH  ");
        var answer = TwoCheckoutSamples.List();
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, answer);

        await harness.Gateway.GetStatusAsync(TwoCheckoutSamples.Reference, CancellationToken.None);

        var header = harness.Handler.Requests.Single().Headers["X-Avangate-Authentication"];
        Assert.Contains("code=\"TESTMERCH\"", header, StringComparison.Ordinal);
    }

    /// <summary>No refusal of a setting repeats a secret.</summary>
    [Fact]
    public async Task Refusals_NeverRepeatASecret()
    {
        var harness = With(TwoCheckoutConfigKeys.Mode, "typo");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => StartPaymentAsync(harness));

        Assert.DoesNotContain(GatewayHarness.SecretWord, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.SecretKey, ex.Message, StringComparison.Ordinal);
    }
}
