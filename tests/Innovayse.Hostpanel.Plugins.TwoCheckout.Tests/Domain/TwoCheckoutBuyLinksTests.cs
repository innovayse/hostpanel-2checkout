using System.Security.Cryptography;
using System.Text;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>
/// The signed hosted buy link: what it carries, what is signed, and that the secret word never travels in it.
/// </summary>
public sealed class TwoCheckoutBuyLinksTests
{
    /// <summary>The secret word the tests sign with; asserted never to appear in a link.</summary>
    private const string SecretWord = "secret-word-test-VALUE";

    /// <summary>The return address the tests use; it holds a query, an ampersand and a space on purpose.</summary>
    private const string ReturnUrl = "https://panel.example.test/invoices/1?paid=1&x=y z";

    /// <summary>The serialized return address in a signature: its byte length, 50, and the address.</summary>
    private const string SerializedReturnUrl = "50" + ReturnUrl;

    /// <summary>The US dollar.</summary>
    private static readonly TwoCheckoutCurrency Dollars = TwoCheckoutCurrencies.FromAlpha("USD")
        ?? throw new InvalidOperationException("USD is missing.");

    /// <summary>Builds a link request for the tests.</summary>
    /// <param name="mode">Whether the link asks for a test order.</param>
    /// <param name="productName">The product name.</param>
    /// <returns>The link request.</returns>
    private static TwoCheckoutBuyLink Link(
        TwoCheckoutMode mode = TwoCheckoutMode.Test,
        string productName = "Invoice INV-1")
    {
        return new TwoCheckoutBuyLink("TESTMERCH", Dollars, 1050, productName, "hostpanel-INV-1", ReturnUrl, mode);
    }

    /// <summary>A link for a mode that is not defined is refused, never made a link for real money.</summary>
    [Fact]
    public void Create_UndefinedMode_Throws()
    {
        var link = Link((TwoCheckoutMode)99);

        Assert.Throws<ArgumentOutOfRangeException>(() => TwoCheckoutBuyLinks.Create(link, SecretWord));
    }

    /// <summary>Splits a link into its decoded parameters, in the order they appear.</summary>
    /// <param name="url">The link.</param>
    /// <returns>The parameter names and decoded values.</returns>
    private static List<KeyValuePair<string, string>> Parameters(string url)
    {
        var query = url[(url.IndexOf('?', StringComparison.Ordinal) + 1)..];
        return query.Split('&')
            .Select(pair => pair.Split('=', 2))
            .Select(parts => new KeyValuePair<string, string>(
                Uri.UnescapeDataString(parts[0]),
                Uri.UnescapeDataString(parts[1])))
            .ToList();
    }

    /// <summary>
    /// Computes the HMAC-SHA256 of a message the way the 2Checkout documentation describes, independently of the code
    /// under test.
    /// </summary>
    /// <param name="message">The serialized values.</param>
    /// <returns>The hash as lower-case hex.</returns>
    private static string Hmac(string message)
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(SecretWord), Encoding.UTF8.GetBytes(message));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>The link opens the hosted checkout over https.</summary>
    [Fact]
    public void Create_OpensTheHostedCheckout()
    {
        var url = TwoCheckoutBuyLinks.Create(Link(), SecretWord);

        Assert.StartsWith("https://secure.2checkout.com/checkout/buy/?", url, StringComparison.Ordinal);
    }

    /// <summary>
    /// The link describes one dynamic product with the amount, currency, reference and return address of the payment.
    /// </summary>
    [Fact]
    public void Create_CarriesTheDynamicProductOfThePayment()
    {
        var link = TwoCheckoutBuyLinks.Create(Link(), SecretWord);

        var parameters = Parameters(link).ToDictionary(p => p.Key, p => p.Value);

        Assert.Equal("TESTMERCH", parameters["merchant"]);
        Assert.Equal("1", parameters["dynamic"]);
        Assert.Equal("0", parameters["tangible"]);
        Assert.Equal("USD", parameters["currency"]);
        Assert.Equal("10.50", parameters["price"]);
        Assert.Equal("Invoice INV-1", parameters["prod"]);
        Assert.Equal("1", parameters["qty"]);
        Assert.Equal("PRODUCT", parameters["type"]);
        Assert.Equal("hostpanel-INV-1", parameters["order-ext-ref"]);
        Assert.Equal(ReturnUrl, parameters["return-url"]);
        Assert.Equal("redirect", parameters["return-type"]);
    }

    /// <summary>
    /// The signature covers exactly the parameters 2Checkout requires a signature for, sorted by name, and no others.
    /// </summary>
    [Fact]
    public void Create_SignsTheRequiredParametersOnly()
    {
        var parameters = Parameters(TwoCheckoutBuyLinks.Create(Link(), SecretWord))
            .ToDictionary(p => p.Key, p => p.Value);

        // Sorted: currency, order-ext-ref, price, prod, qty, return-type, return-url, type. Each value is its byte
        // length and the value.
        var serialized = "3USD"
            + "15hostpanel-INV-1"
            + "510.50"
            + "13Invoice INV-1"
            + "11"
            + "8redirect"
            + SerializedReturnUrl
            + "7PRODUCT";

        Assert.Equal(Hmac(serialized), parameters["signature"]);
    }

    /// <summary>A test link asks for a test order, and a live link never does.</summary>
    [Fact]
    public void Create_TestFlagFollowsTheMode()
    {
        var test = Parameters(TwoCheckoutBuyLinks.Create(Link(TwoCheckoutMode.Test), SecretWord));
        var live = Parameters(TwoCheckoutBuyLinks.Create(Link(TwoCheckoutMode.Live), SecretWord));

        Assert.Contains(test, p => p.Key == "test" && p.Value == "1");
        Assert.DoesNotContain(live, p => p.Key == "test");
    }

    /// <summary>The secret word is never part of the link, in clear or encoded.</summary>
    [Fact]
    public void Create_NeverCarriesTheSecretWord()
    {
        var url = TwoCheckoutBuyLinks.Create(Link(), SecretWord);

        Assert.DoesNotContain(SecretWord, url, StringComparison.Ordinal);
        Assert.DoesNotContain(Uri.EscapeDataString(SecretWord), url, StringComparison.Ordinal);
    }

    /// <summary>
    /// A product name or return address that holds the characters of a query cannot add or change a parameter.
    /// </summary>
    [Fact]
    public void Create_SpecialCharacters_AreEscapedAndAddNoParameter()
    {
        var url = TwoCheckoutBuyLinks.Create(Link(productName: "A&price=1#b"), SecretWord);
        var parameters = Parameters(url);

        Assert.Single(parameters, p => p.Key == "price");
        Assert.Equal("A&price=1#b", parameters.Single(p => p.Key == "prod").Value);
        Assert.DoesNotContain("#", url, StringComparison.Ordinal);
    }

    /// <summary>
    /// The signature is computed on the unescaped values, not on the escaped ones, as the documentation says.
    /// </summary>
    [Fact]
    public void Create_SignsTheUnescapedValues()
    {
        var link = TwoCheckoutBuyLinks.Create(Link(productName: "Ünïcode name"), SecretWord);

        var parameters = Parameters(link).ToDictionary(p => p.Key, p => p.Value);

        var serialized = "3USD"
            + "15hostpanel-INV-1"
            + "510.50"
            + "14Ünïcode name"
            + "11"
            + "8redirect"
            + SerializedReturnUrl
            + "7PRODUCT";

        Assert.Equal(Hmac(serialized), parameters["signature"]);
    }

    /// <summary>
    /// Another amount gives another signature, so the amount cannot be changed without the secret word.
    /// </summary>
    [Fact]
    public void Create_OtherAmount_GivesAnotherSignature()
    {
        var first = Parameters(TwoCheckoutBuyLinks.Create(Link(), SecretWord)).Single(p => p.Key == "signature");
        var other = Parameters(TwoCheckoutBuyLinks.Create(Link() with { AmountMinor = 1051 }, SecretWord))
            .Single(p => p.Key == "signature");

        Assert.NotEqual(first.Value, other.Value);
    }
}
