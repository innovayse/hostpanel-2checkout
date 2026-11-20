using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>
/// The payer's e-mail address and the language in the buy link: they are conveniences, never signed, and never able to
/// change the signature of what is charged.
/// </summary>
public sealed class TwoCheckoutBuyLinksPrefillTests
{
    /// <summary>The secret word the tests sign with.</summary>
    private const string SecretWord = "secret-word-test-VALUE";

    /// <summary>The US dollar.</summary>
    private static readonly TwoCheckoutCurrency Dollars = TwoCheckoutCurrencies.FromAlpha("USD")
        ?? throw new InvalidOperationException("USD is missing.");

    /// <summary>Builds a link request with the payer's details.</summary>
    /// <param name="email">The payer's e-mail address, or <see langword="null"/>.</param>
    /// <param name="language">The language, or <see langword="null"/>.</param>
    /// <returns>The link request.</returns>
    private static TwoCheckoutBuyLink Link(string? email = null, string? language = null)
    {
        return new TwoCheckoutBuyLink(
            "TESTMERCH",
            Dollars,
            1050,
            "Invoice INV-1",
            "hostpanel-INV-1",
            "https://panel.example.test/back",
            TwoCheckoutMode.Test,
            email,
            language);
    }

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

    /// <summary>A usable address and language are put in the link as <c>email</c> and <c>language</c>.</summary>
    [Fact]
    public void Create_WithAnEmailAndALanguage_CarriesThem()
    {
        var parameters = Parameters(TwoCheckoutBuyLinks.Create(Link(" payer@example.test ", "de-AT"), SecretWord));

        Assert.Equal("payer@example.test", parameters["email"]);
        Assert.Equal("de", parameters["language"]);
    }

    /// <summary>The details are not part of the signature: the link is signed exactly as it is without them.</summary>
    [Fact]
    public void Create_WithAnEmailAndALanguage_SignsExactlyWhatIsSignedWithout()
    {
        var plain = Parameters(TwoCheckoutBuyLinks.Create(Link(), SecretWord));
        var prefilled = Parameters(TwoCheckoutBuyLinks.Create(Link("payer@example.test", "en"), SecretWord));

        Assert.Equal(plain["signature"], prefilled["signature"]);
    }

    /// <summary>A link without usable details has neither parameter.</summary>
    /// <param name="email">The address as the host knows it.</param>
    /// <param name="language">The language as the host names it.</param>
    [Theory]
    [InlineData(null, null)]
    [InlineData("not an address", "xx")]
    [InlineData("", "")]
    public void Create_WithoutUsableDetails_CarriesNeither(string? email, string? language)
    {
        var parameters = Parameters(TwoCheckoutBuyLinks.Create(Link(email, language), SecretWord));

        Assert.DoesNotContain("email", parameters.Keys);
        Assert.DoesNotContain("language", parameters.Keys);
    }

    /// <summary>The address is escaped, so it can never add a parameter to the link.</summary>
    [Fact]
    public void Create_EmailWithSpecialCharacters_IsEscaped()
    {
        var url = TwoCheckoutBuyLinks.Create(Link("a+b&c=d@example.test"), SecretWord);

        var parameters = Parameters(url);
        Assert.Equal("a+b&c=d@example.test", parameters["email"]);
        Assert.DoesNotContain("c", parameters.Keys);
    }
}
