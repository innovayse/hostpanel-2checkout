namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// Reads 2Checkout's upper-case status words, separated by underscores or hyphens, into this plugin's enums.
/// </summary>
internal static class TwoCheckoutWire
{
    /// <summary>
    /// Reads a word such as <c>COMPLETE</c> or <c>AUTHRECEIVED</c> into the enum member named <c>Complete</c> or
    /// <c>AuthReceived</c>. A word that is empty, holds anything but letters, or is not a member answers
    /// <paramref name="unknown"/>, so a status 2Checkout adds later never throws and never counts as success.
    /// </summary>
    /// <typeparam name="TEnum">The status enum.</typeparam>
    /// <param name="raw">The word as 2Checkout sent it; may be <see langword="null"/>.</param>
    /// <param name="unknown">The member to answer for a word that is not understood.</param>
    /// <returns>The member that names the word, or <paramref name="unknown"/>.</returns>
    public static TEnum Parse<TEnum>(string? raw, TEnum unknown)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrEmpty(raw))
        {
            return unknown;
        }

        var key = raw.Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);

        // Letters only: Enum.TryParse also reads a number or a comma separated list as a combination of members.
        if (key.Length == 0 || !key.All(char.IsAsciiLetter))
        {
            return unknown;
        }

        return Enum.TryParse(key, true, out TEnum value) && Enum.IsDefined(value) ? value : unknown;
    }
}
