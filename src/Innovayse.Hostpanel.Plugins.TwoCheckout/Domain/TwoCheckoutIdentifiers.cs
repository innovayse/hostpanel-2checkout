namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// The identifiers this plugin makes or accepts: the external reference of an order, which is also the gateway order id, and
/// the merchant code. Both are plain ASCII words, so one can never carry a character that changes a URL, a query or a header.
/// </summary>
internal static class TwoCheckoutIdentifiers
{
    /// <summary>The text the external reference starts with, so an order of another system in the same account is never taken for one of the host.</summary>
    public const string ReferencePrefix = "hostpanel-";

    /// <summary>The longest order number that becomes part of an external reference.</summary>
    public const int MaxOrderNumberLength = 50;

    /// <summary>The longest merchant code accepted.</summary>
    public const int MaxMerchantCodeLength = 64;

    /// <summary>Builds the external reference, and with it the gateway order id, of a payment.</summary>
    /// <param name="orderNumber">The host's order number of the payment attempt.</param>
    /// <returns>The reference: <see cref="ReferencePrefix"/> followed by the order number.</returns>
    /// <exception cref="ArgumentException"><paramref name="orderNumber"/> is empty, too long or holds a character other than a letter, a digit, a dot, a hyphen or an underscore.</exception>
    public static string ExternalReferenceFor(string orderNumber)
    {
        if (!IsPlain(orderNumber, MaxOrderNumberLength))
        {
            throw new ArgumentException(
                $"The order number must be 1 to {MaxOrderNumberLength} letters, digits, dots, hyphens or underscores.",
                nameof(orderNumber));
        }

        return ReferencePrefix + orderNumber;
    }

    /// <summary>Tells whether a text is usable as a merchant code.</summary>
    /// <param name="merchantCode">The merchant code as saved; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for 1 to 64 letters, digits, dots, hyphens and underscores.</returns>
    public static bool IsMerchantCode(string? merchantCode)
    {
        return IsPlain(merchantCode, MaxMerchantCodeLength);
    }

    /// <summary>Tells whether a text is a plain word of at most a given length.</summary>
    /// <param name="value">The text; may be <see langword="null"/>.</param>
    /// <param name="maxLength">The longest allowed length.</param>
    /// <returns><see langword="true"/> when the text is not empty, not longer than <paramref name="maxLength"/> and holds only ASCII letters, digits, dots, hyphens and underscores.</returns>
    private static bool IsPlain(string? value, int maxLength)
    {
        return !string.IsNullOrEmpty(value)
            && value.Length <= maxLength
            && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
    }
}
