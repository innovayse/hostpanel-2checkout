using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Application;

/// <summary>Starting a payment with the payer's e-mail address, name, phone number, billing country and language: all
/// reach the buy link as conveniences, and the personal details never reach a log line.</summary>
public sealed class TwoCheckoutPrefillPaymentTests
{
    /// <summary>The payer's address every test uses; asserted never to be logged.</summary>
    private const string PayerEmail = "payer@example.test";

    /// <summary>The payer's name every test uses; asserted never to be logged.</summary>
    private const string PayerName = "Jane Example";

    /// <summary>The payer's phone number every test uses; asserted never to be logged.</summary>
    private const string PayerPhone = "+1 555 0100";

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

    /// <summary>The name, phone number and billing country of the instruction are in the link, and none of them
    /// reaches a log line.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithNamePhoneAndCountry_PutsThemInTheLinkAndLogsNothing()
    {
        var harness = new GatewayHarness();
        var instruction = TwoCheckoutSamples.Instruction() with
        {
            PayerName = PayerName,
            PayerPhone = PayerPhone,
            BillingCountry = "am",
        };

        var session = await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);

        var parameters = Parameters(session.RedirectUrl);
        Assert.Equal(PayerName, parameters["name"]);
        Assert.Equal(PayerPhone, parameters["phone"]);
        Assert.Equal("AM", parameters["country"]);
        Assert.Empty(harness.Handler.Requests);
        Assert.DoesNotContain(
            harness.Logger.Entries,
            e => e.Message.Contains(PayerName, StringComparison.Ordinal)
                || e.Message.Contains(PayerPhone, StringComparison.Ordinal));
    }

    /// <summary>An instruction without them gives a link with none of the three parameters.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithoutNamePhoneAndCountry_AddsNoParameter()
    {
        var session = await new GatewayHarness().Gateway.CreatePaymentAsync(
            TwoCheckoutSamples.Instruction(), CancellationToken.None);

        var parameters = Parameters(session.RedirectUrl);
        Assert.DoesNotContain("name", parameters.Keys);
        Assert.DoesNotContain("phone", parameters.Keys);
        Assert.DoesNotContain("country", parameters.Keys);
    }

    /// <summary>The name, phone number and country do not change the signature, so they cannot alter what is
    /// charged.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_NamePhoneAndCountry_DoNotChangeTheSignature()
    {
        var harness = new GatewayHarness();
        var plain = await harness.Gateway.CreatePaymentAsync(
            TwoCheckoutSamples.Instruction(), CancellationToken.None);
        var instruction = TwoCheckoutSamples.Instruction() with
        {
            PayerName = PayerName,
            PayerPhone = PayerPhone,
            BillingCountry = "AM",
        };

        var prefilled = await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);

        Assert.Equal(Parameters(plain.RedirectUrl)["signature"], Parameters(prefilled.RedirectUrl)["signature"]);
    }
}
