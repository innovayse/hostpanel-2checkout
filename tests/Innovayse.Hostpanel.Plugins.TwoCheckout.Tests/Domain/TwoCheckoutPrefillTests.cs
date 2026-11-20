using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>Which of the payer's details may be put in the buy link: a plain e-mail address and a language the
/// checkout is known to offer.</summary>
public sealed class TwoCheckoutPrefillTests
{
    /// <summary>A plain address is taken, without the spaces a pasted value carries.</summary>
    /// <param name="email">The address as the host knows it.</param>
    /// <param name="expected">The address that is put in the link.</param>
    [Theory]
    [InlineData("payer@example.test", "payer@example.test")]
    [InlineData("  payer@example.test ", "payer@example.test")]
    [InlineData("first.last+tag@example.test", "first.last+tag@example.test")]
    public void Email_PlainAddress_IsTaken(string email, string expected)
    {
        Assert.Equal(expected, TwoCheckoutPrefill.Email(email));
    }

    /// <summary>No address, a blank one or one that is not a plain address is left out.</summary>
    /// <param name="email">The address as the host knows it.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not an address")]
    [InlineData("Payer <payer@example.test>")]
    [InlineData("a@b@example.test")]
    public void Email_UnusableAddress_IsLeftOut(string? email)
    {
        Assert.Null(TwoCheckoutPrefill.Email(email));
    }

    /// <summary>An address over the longest allowed length is left out, and one of exactly that length is
    /// taken.</summary>
    [Fact]
    public void Email_LengthLimit_IsEnforced()
    {
        const string domain = "@example.test";
        var longest = new string('a', TwoCheckoutPrefill.MaxEmailLength - domain.Length) + domain;
        var tooLong = "a" + longest;

        Assert.Equal(TwoCheckoutPrefill.MaxEmailLength, longest.Length);
        Assert.NotNull(TwoCheckoutPrefill.Email(longest));
        Assert.Null(TwoCheckoutPrefill.Email(tooLong));
    }

    /// <summary>A language the checkout is known to offer is taken as its lower case two letter code, whatever the case
    /// or the region.</summary>
    /// <param name="language">The language as the host names it.</param>
    /// <param name="expected">The code that is put in the link.</param>
    [Theory]
    [InlineData("en", "en")]
    [InlineData("RU", "ru")]
    [InlineData("de-AT", "de")]
    [InlineData(" fr_CA ", "fr")]
    public void Language_OfferedLanguage_IsTaken(string language, string expected)
    {
        Assert.Equal(expected, TwoCheckoutPrefill.Language(language));
    }

    /// <summary>No language, a blank one or one the checkout is not known to offer is left out.</summary>
    /// <param name="language">The language as the host names it.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("hy")]
    [InlineData("xx")]
    [InlineData("-")]
    [InlineData("en&evil=1")]
    public void Language_UnknownLanguage_IsLeftOut(string? language)
    {
        Assert.Null(TwoCheckoutPrefill.Language(language));
    }
}
