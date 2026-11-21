using System.Net.Mail;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// Decides which of the payer's details may be put in the buy link: the e-mail address, the name, the phone number,
/// the billing country and the language of the checkout. A detail that 2Checkout may not understand is left out, so a
/// strange value never spoils the link or the payment.
/// </summary>
internal static class TwoCheckoutPrefill
{
    /// <summary>The longest e-mail address put in a link, in characters.</summary>
    public const int MaxEmailLength = 255;

    /// <summary>The longest name put in a link, in characters. A limit of this plugin, not one 2Checkout states.</summary>
    public const int MaxNameLength = 100;

    /// <summary>The longest phone number put in a link, in characters. A limit of this plugin, not 2Checkout's.</summary>
    public const int MaxPhoneLength = 30;

    /// <summary>The length of a country code: two letters.</summary>
    public const int CountryCodeLength = 2;

    /// <summary>
    /// The ISO 639-1 languages the plugin asks the checkout to show. An assumption: 2Checkout's checkout offers them,
    /// and one it does not offer is simply not asked for (see the README).
    /// </summary>
    private static readonly HashSet<string> Languages = new(StringComparer.Ordinal)
    {
        "bg", "cs", "da", "de", "el", "en", "es", "fi", "fr", "he", "hu", "it", "ja", "nl", "no", "pl", "pt", "ro",
        "ru", "sv", "tr", "zh",
    };

    /// <summary>Takes the payer's e-mail address when it is a plain address the checkout can be given.</summary>
    /// <param name="email">The address the host knows; may be <see langword="null"/>.</param>
    /// <returns>The trimmed address, or <see langword="null"/> when there is none or it is not usable.</returns>
    public static string? Email(string? email)
    {
        var trimmed = email?.Trim();
        return !string.IsNullOrEmpty(trimmed)
            && trimmed.Length <= MaxEmailLength
            && MailAddress.TryCreate(trimmed, out var parsed)
            && string.Equals(parsed.Address, trimmed, StringComparison.Ordinal)
            ? trimmed
            : null;
    }

    /// <summary>Takes the payer's full name when it is a plain text of a usable length.</summary>
    /// <param name="name">The name the host knows; may be <see langword="null"/>.</param>
    /// <returns>The trimmed name, or <see langword="null"/> when there is none or it is not usable.</returns>
    public static string? Name(string? name)
    {
        return Text(name, MaxNameLength);
    }

    /// <summary>Takes the payer's phone number when it is a plain text of a usable length.</summary>
    /// <param name="phone">The number as the client entered it; may be <see langword="null"/>.</param>
    /// <returns>The trimmed number, or <see langword="null"/> when there is none or it is not usable.</returns>
    public static string? Phone(string? phone)
    {
        return Text(phone, MaxPhoneLength);
    }

    /// <summary>Takes the billing country when it is a two letter code.</summary>
    /// <param name="country">The ISO 3166-1 alpha-2 code the host knows; may be <see langword="null"/>.</param>
    /// <returns>The upper case code, or <see langword="null"/> when there is none or it is not two letters.</returns>
    public static string? Country(string? country)
    {
        var trimmed = country?.Trim();
        return trimmed is { Length: CountryCodeLength } && trimmed.All(char.IsAsciiLetter)
            ? trimmed.ToUpperInvariant()
            : null;
    }

    /// <summary>
    /// Takes the language of the payer when the checkout is known to offer it. A region (<c>de-AT</c>) is ignored and
    /// case does not matter.
    /// </summary>
    /// <param name="language">The language the host named; may be <see langword="null"/>.</param>
    /// <returns>The lower case two letter code, or <see langword="null"/> when there is none or it is not
    /// offered.</returns>
    public static string? Language(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return null;
        }

        var code = language.Trim();
        var separator = code.IndexOfAny(['-', '_']);
        var primary = (separator < 0 ? code : code[..separator]).ToLowerInvariant();
        return Languages.Contains(primary) ? primary : null;
    }

    /// <summary>Takes a free text detail when it is not empty, not too long and holds no control character.</summary>
    /// <param name="text">The text the host knows; may be <see langword="null"/>.</param>
    /// <param name="maxLength">The longest length taken, in characters.</param>
    /// <returns>The trimmed text, or <see langword="null"/> when there is none or it is not usable.</returns>
    private static string? Text(string? text, int maxLength)
    {
        var trimmed = text?.Trim();
        return !string.IsNullOrEmpty(trimmed) && trimmed.Length <= maxLength && !trimmed.Any(char.IsControl)
            ? trimmed
            : null;
    }
}
