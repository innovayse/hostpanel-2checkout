using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Application;

/// <summary>Starting a payment with the payer's e-mail address and language: both reach the buy link as conveniences,
/// and the personal address never reaches a log line.</summary>
public sealed class TwoCheckoutPrefillPaymentTests
{
    /// <summary>The payer's address every test uses; asserted never to be logged.</summary>
    private const string PayerEmail = "payer@example.test";

    /// <summary>Splits a link into its decoded parameters.</summary>
    /// <param name="url">The link.</param>
    /// <returns>The parameters by name.</returns>
    private static Dictionary<string, string> Parameters(string url)
    {
        var query = url[(url.IndexOf('?', StringComparison.Ordinal) + 1)..];
        return query.Split('&')
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(parts => Uri.UnescapeDataString(parts[0]), parts => Uri.UnescapeDataString(parts[1]));
    }

    /// <summary>The address and the language of the instruction are in the link.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithEmailAndLanguage_PutsThemInTheLink()
    {
        var harness = new GatewayHarness();
        var instruction = TwoCheckoutSamples.Instruction() with { PayerEmail = PayerEmail, Language = "ru" };

        var session = await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);

        var parameters = Parameters(session.RedirectUrl);
        Assert.Equal(PayerEmail, parameters["email"]);
        Assert.Equal("ru", parameters["language"]);
        Assert.Empty(harness.Handler.Requests);
        Assert.DoesNotContain(harness.Logger.Entries, e => e.Message.Contains(PayerEmail, StringComparison.Ordinal));
    }

    /// <summary>An instruction without them gives the same link as before: no extra parameter.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithoutEmailAndLanguage_AddsNoParameter()
    {
        var harness = new GatewayHarness();

        var session = await harness.Gateway.CreatePaymentAsync(
            TwoCheckoutSamples.Instruction(), CancellationToken.None);

        var parameters = Parameters(session.RedirectUrl);
        Assert.DoesNotContain("email", parameters.Keys);
        Assert.DoesNotContain("language", parameters.Keys);
    }

    /// <summary>Neither detail changes the signature, so the host can sign the same payment with or without
    /// them.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_EmailAndLanguage_DoNotChangeTheSignature()
    {
        var harness = new GatewayHarness();
        var plain = await harness.Gateway.CreatePaymentAsync(
            TwoCheckoutSamples.Instruction(), CancellationToken.None);
        var instruction = TwoCheckoutSamples.Instruction() with { PayerEmail = PayerEmail, Language = "de" };

        var prefilled = await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);

        Assert.Equal(Parameters(plain.RedirectUrl)["signature"], Parameters(prefilled.RedirectUrl)["signature"]);
    }
}
