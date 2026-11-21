using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>Which of the payer's details may be put in the buy link: a plain e-mail address, a name, a phone number,
/// a two letter country and a language the checkout is known to offer.</summary>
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

    /// <summary>A plain name or phone number is taken, without the spaces a pasted value carries.</summary>
    /// <param name="value">The value as the host knows it.</param>
    /// <param name="expected">The value that is put in the link.</param>
    [Theory]
    [InlineData("Jane Example", "Jane Example")]
    [InlineData("  Jane Example ", "Jane Example")]
    [InlineData("Zoë O'Brien-Smith", "Zoë O'Brien-Smith")]
    public void Name_PlainText_IsTaken(string value, string expected)
    {
        Assert.Equal(expected, TwoCheckoutPrefill.Name(value));
    }

    /// <summary>No name, a blank one or one with a control character is left out.</summary>
    /// <param name="value">The value as the host knows it.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Jane\nExample")]
    [InlineData("Jane\tExample")]
    [InlineData("Jane\u0000Example")]
    public void Name_UnusableText_IsLeftOut(string? value)
    {
        Assert.Null(TwoCheckoutPrefill.Name(value));
    }

    /// <summary>A name of exactly the longest length is taken, and one character more is left out.</summary>
    [Fact]
    public void Name_LengthLimit_IsEnforced()
    {
        Assert.NotNull(TwoCheckoutPrefill.Name(new string('a', TwoCheckoutPrefill.MaxNameLength)));
        Assert.Null(TwoCheckoutPrefill.Name(new string('a', TwoCheckoutPrefill.MaxNameLength + 1)));
    }

    /// <summary>A phone number as the client typed it is taken, trimmed.</summary>
    /// <param name="value">The value as the host knows it.</param>
    /// <param name="expected">The value that is put in the link.</param>
    [Theory]
    [InlineData("+1 555 0100", "+1 555 0100")]
    [InlineData(" (555) 010-0100 ", "(555) 010-0100")]
    public void Phone_PlainText_IsTaken(string value, string expected)
    {
        Assert.Equal(expected, TwoCheckoutPrefill.Phone(value));
    }

    /// <summary>No number, a blank one, one with a control character or one that is too long is left out.</summary>
    [Fact]
    public void Phone_UnusableText_IsLeftOut()
    {
        Assert.Null(TwoCheckoutPrefill.Phone(null));
        Assert.Null(TwoCheckoutPrefill.Phone("  "));
        Assert.Null(TwoCheckoutPrefill.Phone("555\r\n0100"));
        Assert.NotNull(TwoCheckoutPrefill.Phone(new string('5', TwoCheckoutPrefill.MaxPhoneLength)));
        Assert.Null(TwoCheckoutPrefill.Phone(new string('5', TwoCheckoutPrefill.MaxPhoneLength + 1)));
    }

    /// <summary>A two letter code is taken as upper case, whatever its case or the spaces around it.</summary>
    /// <param name="value">The country as the host knows it.</param>
    /// <param name="expected">The code that is put in the link.</param>
    [Theory]
    [InlineData("AM", "AM")]
    [InlineData("am", "AM")]
    [InlineData(" de ", "DE")]
    public void Country_TwoLetterCode_IsTaken(string value, string expected)
    {
        Assert.Equal(expected, TwoCheckoutPrefill.Country(value));
    }

    /// <summary>No country, or anything that is not exactly two letters, is left out.</summary>
    /// <param name="value">The country as the host knows it.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("USA")]
    [InlineData("A1")]
    [InlineData("A&")]
    [InlineData("Armenia")]
    public void Country_NotATwoLetterCode_IsLeftOut(string? value)
    {
        Assert.Null(TwoCheckoutPrefill.Country(value));
    }
}
