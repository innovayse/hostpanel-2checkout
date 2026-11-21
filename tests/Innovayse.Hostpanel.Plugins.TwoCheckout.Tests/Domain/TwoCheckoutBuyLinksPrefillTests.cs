using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>
/// The payer's e-mail address, name, phone number, billing country and the language in the buy link: they are
/// conveniences, never signed, and never able to change the signature of what is charged.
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
    /// <param name="name">The payer's name, or <see langword="null"/>.</param>
    /// <param name="phone">The payer's phone number, or <see langword="null"/>.</param>
    /// <param name="country">The billing country, or <see langword="null"/>.</param>
    /// <returns>The link request.</returns>
    private static TwoCheckoutBuyLink Link(
        string? email = null,
        string? language = null,
        string? name = null,
        string? phone = null,
        string? country = null)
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
            language,
            name,
            phone,
            country);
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

    /// <summary>A usable name, phone number and country are put in the link as <c>name</c>, <c>phone</c> and
    /// <c>country</c>.</summary>
    [Fact]
    public void Create_WithNamePhoneAndCountry_CarriesThem()
    {
        var link = Link(name: " Jane Example ", phone: "+1 555 0100", country: "am");

        var parameters = Parameters(TwoCheckoutBuyLinks.Create(link, SecretWord));

        Assert.Equal("Jane Example", parameters["name"]);
        Assert.Equal("+1 555 0100", parameters["phone"]);
        Assert.Equal("AM", parameters["country"]);
    }

    /// <summary>None of the new details is signed: the link is signed exactly as it is without them.</summary>
    [Fact]
    public void Create_WithNamePhoneAndCountry_SignsExactlyWhatIsSignedWithout()
    {
        var plain = Parameters(TwoCheckoutBuyLinks.Create(Link(), SecretWord));
        var prefilled = Parameters(
            TwoCheckoutBuyLinks.Create(
                Link("payer@example.test", "en", "Jane Example", "+1 555 0100", "AM"), SecretWord));

        Assert.Equal(plain["signature"], prefilled["signature"]);
    }

    /// <summary>Details that are not usable are left out of the link instead of spoiling it.</summary>
    /// <param name="name">The name as the host knows it.</param>
    /// <param name="phone">The phone number as the host knows it.</param>
    /// <param name="country">The country as the host knows it.</param>
    [Theory]
    [InlineData(null, null, null)]
    [InlineData("", " ", "")]
    [InlineData("Jane\r\nExample", "555\n0100", "USA")]
    public void Create_WithoutUsableNamePhoneAndCountry_CarriesNone(string? name, string? phone, string? country)
    {
        var link = Link(name: name, phone: phone, country: country);

        var parameters = Parameters(TwoCheckoutBuyLinks.Create(link, SecretWord));

        Assert.DoesNotContain("name", parameters.Keys);
        Assert.DoesNotContain("phone", parameters.Keys);
        Assert.DoesNotContain("country", parameters.Keys);
    }

    /// <summary>A name with special characters is escaped, so it can never add a parameter to the link.</summary>
    [Fact]
    public void Create_NameWithSpecialCharacters_IsEscaped()
    {
        var url = TwoCheckoutBuyLinks.Create(Link(name: "A&B=C+D"), SecretWord);

        var parameters = Parameters(url);
        Assert.Equal("A&B=C+D", parameters["name"]);
        Assert.DoesNotContain("B", parameters.Keys);
    }
}
