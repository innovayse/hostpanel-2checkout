using System.Net.Mail;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// Decides which of the payer's details may be put in the buy link: the e-mail address and the language of the
/// checkout. A detail that 2Checkout may not understand is left out, so a strange value never spoils the link or the
/// payment.
/// </summary>
internal static class TwoCheckoutPrefill
{
    /// <summary>The longest e-mail address put in a link, in characters.</summary>
    public const int MaxEmailLength = 255;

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
}
