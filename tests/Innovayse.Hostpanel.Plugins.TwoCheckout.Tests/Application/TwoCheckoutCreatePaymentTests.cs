using System.Security.Cryptography;
using System.Text;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Application;

/// <summary>Starting a payment: the signed hosted buy link, made without any call to 2Checkout.</summary>
public sealed class TwoCheckoutCreatePaymentTests
{
    /// <summary>Splits a link into its decoded parameters.</summary>
    /// <param name="url">The link.</param>
    /// <returns>The parameter names and decoded values.</returns>
    private static Dictionary<string, string> Parameters(string url)
    {
        var query = url[(url.IndexOf('?', StringComparison.Ordinal) + 1)..];
        return query.Split('&')
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(parts => Uri.UnescapeDataString(parts[0]), parts => Uri.UnescapeDataString(parts[1]));
    }

    /// <summary>
    /// The gateway order id is the external reference, with the prefix, and the payer is sent to the hosted
    /// checkout of 2Checkout.
    /// </summary>
    [Fact]
    public async Task CreatePayment_ReturnsTheReferenceAndTheHostedCheckout()
    {
        var harness = new GatewayHarness();

        var session = await harness.Gateway.CreatePaymentAsync(
            TwoCheckoutSamples.Instruction(),
            CancellationToken.None);

        Assert.Equal(TwoCheckoutSamples.Reference, session.GatewayOrderId);
        var uri = new Uri(session.RedirectUrl);
        Assert.Equal("https", uri.Scheme);
        Assert.Equal("secure.2checkout.com", uri.Host);
        Assert.Equal("/checkout/buy/", uri.AbsolutePath);
    }

    /// <summary>Starting a payment calls nothing: the order does not exist until the payer pays.</summary>
    [Fact]
    public async Task CreatePayment_MakesNoCallToTwoCheckout()
    {
        var harness = new GatewayHarness();

        await harness.Gateway.CreatePaymentAsync(TwoCheckoutSamples.Instruction(), CancellationToken.None);

        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// The link carries the amount to the cent, the configured currency, the merchant code, the reference
    /// and the return address.
    /// </summary>
    [Fact]
    public async Task CreatePayment_LinkCarriesWhatThePayerPays()
    {
        var harness = new GatewayHarness();
        var instruction = TwoCheckoutSamples.Instruction(amountMinor: 1050);

        var session = await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);
        var parameters = Parameters(session.RedirectUrl);

        Assert.Equal(GatewayHarness.MerchantCode, parameters["merchant"]);
        Assert.Equal("USD", parameters["currency"]);
        Assert.Equal("10.50", parameters["price"]);
        Assert.Equal("1", parameters["qty"]);
        Assert.Equal("Hosting plan", parameters["prod"]);
        Assert.Equal(TwoCheckoutSamples.Reference, parameters["order-ext-ref"]);
        Assert.Equal("https://panel.example.test/invoices/1001", parameters["return-url"]);
    }

    /// <summary>A currency with no decimal places is written in whole units.</summary>
    [Fact]
    public async Task CreatePayment_YenAmount_IsWrittenInWholeUnits()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [TwoCheckoutConfigKeys.Currency] = "JPY" });
        var instruction = TwoCheckoutSamples.Instruction(amountMinor: 1050);

        var session = await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);
        var parameters = Parameters(session.RedirectUrl);

        Assert.Equal("JPY", parameters["currency"]);
        Assert.Equal("1050", parameters["price"]);
    }

    /// <summary>A payment without a description is named after the invoice.</summary>
    [Fact]
    public async Task CreatePayment_NoDescription_NamesTheInvoice()
    {
        var harness = new GatewayHarness();
        var instruction = TwoCheckoutSamples.Instruction(description: null);

        var session = await harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None);

        Assert.Equal("Invoice INV-1001", Parameters(session.RedirectUrl)["prod"]);
    }

    /// <summary>
    /// The signature on the link is the HMAC of the serialized signed values under the secret word, and the secret
    /// word is not in the link.
    /// </summary>
    [Fact]
    public async Task CreatePayment_LinkIsSignedWithTheSecretWordAndNeverCarriesIt()
    {
        var harness = new GatewayHarness();

        var session = await harness.Gateway.CreatePaymentAsync(
            TwoCheckoutSamples.Instruction(),
            CancellationToken.None);
        var parameters = Parameters(session.RedirectUrl);

        // currency, order-ext-ref, price, prod, qty, return-type, return-url, type: each value as its byte length and
        // the value.
        var serialized = "3USD"
            + "18hostpanel-INV-1001"
            + "510.50"
            + "12Hosting plan"
            + "11"
            + "8redirect"
            + "40https://panel.example.test/invoices/1001"
            + "7PRODUCT";
        var hash = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(GatewayHarness.SecretWord),
            Encoding.UTF8.GetBytes(serialized));
        Assert.Equal(Convert.ToHexString(hash).ToLowerInvariant(), parameters["signature"]);
        Assert.DoesNotContain(GatewayHarness.SecretWord, session.RedirectUrl, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.SecretKey, session.RedirectUrl, StringComparison.Ordinal);
    }

    /// <summary>
    /// A return address that is not an absolute https address is refused, because the payer comes back to it.
    /// </summary>
    /// <param name="returnUrl">The return address.</param>
    [Theory]
    [InlineData("http://panel.example.test/invoices/1")]
    [InlineData("/invoices/1")]
    [InlineData("javascript:alert(1)")]
    [InlineData("")]
    public async Task CreatePayment_ReturnUrlNotHttps_Throws(string returnUrl)
    {
        var harness = new GatewayHarness();
        var instruction = TwoCheckoutSamples.Instruction(returnUrl: returnUrl);

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None));
    }

    /// <summary>An order number that cannot be a plain reference is refused.</summary>
    [Fact]
    public async Task CreatePayment_UnusableOrderNumber_Throws()
    {
        var harness = new GatewayHarness();
        var instruction = TwoCheckoutSamples.Instruction(orderNumber: "INV 1001");

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None));
    }

    /// <summary>An amount that is not above zero is refused instead of making a link.</summary>
    /// <param name="amountMinor">The amount in minor units.</param>
    [Theory]
    [InlineData(0L)]
    [InlineData(-5L)]
    public async Task CreatePayment_AmountNotPositive_Throws(long amountMinor)
    {
        var harness = new GatewayHarness();
        var instruction = TwoCheckoutSamples.Instruction(amountMinor: amountMinor);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => harness.Gateway.CreatePaymentAsync(instruction, CancellationToken.None));
    }

    /// <summary>A missing instruction is refused.</summary>
    [Fact]
    public async Task CreatePayment_NoInstruction_Throws()
    {
        var harness = new GatewayHarness();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => harness.Gateway.CreatePaymentAsync(null!, CancellationToken.None));
    }

    /// <summary>The gateway can be driven through the SDK contract the host uses.</summary>
    [Fact]
    public async Task CreatePayment_WorksThroughTheHostContract()
    {
        IPaymentPlugin plugin = new GatewayHarness().Gateway;

        var session = await plugin.CreatePaymentAsync(TwoCheckoutSamples.Instruction(), CancellationToken.None);

        Assert.StartsWith("https://secure.2checkout.com/", session.RedirectUrl, StringComparison.Ordinal);
    }
}
