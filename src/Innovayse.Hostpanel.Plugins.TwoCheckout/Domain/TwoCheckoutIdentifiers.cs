using System.Diagnostics.CodeAnalysis;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// The identifiers this plugin makes or accepts: the external reference of an order, which is also the gateway order
/// id, the merchant code, and the error code of a failed call. Each is a plain ASCII word, so none can carry a
/// character that changes a URL, a query, a header or a log line.
/// </summary>
internal static class TwoCheckoutIdentifiers
{
    /// <summary>
    /// The text the external reference starts with, so an order of another system in the same account is never taken
    /// for one of the host.
    /// </summary>
    public const string ReferencePrefix = "hostpanel-";

    /// <summary>The longest order number that becomes part of an external reference.</summary>
    public const int MaxOrderNumberLength = 50;

    /// <summary>The longest merchant code accepted.</summary>
    public const int MaxMerchantCodeLength = 64;

    /// <summary>The longest error code accepted from 2Checkout.</summary>
    public const int MaxErrorCodeLength = 64;

    /// <summary>The longest reference number of an order accepted.</summary>
    public const int MaxRefNoLength = 20;

    /// <summary>Builds the external reference, and with it the gateway order id, of a payment.</summary>
    /// <param name="orderNumber">The host's order number of the payment attempt.</param>
    /// <returns>The reference: <see cref="ReferencePrefix"/> followed by the order number.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="orderNumber"/> is empty, too long or holds a character other than a letter, a digit, a dot, a
    /// hyphen or an underscore.
    /// </exception>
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

    /// <summary>Tells whether a text is an external reference this plugin built.</summary>
    /// <param name="externalReference">The text, as a notification carries it; may be <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> for <see cref="ReferencePrefix"/> followed by a valid order number, so a reference of
    /// another system in the same account is never taken for one of the host.
    /// </returns>
    public static bool IsExternalReference([NotNullWhen(true)] string? externalReference)
    {
        return externalReference is not null
            && externalReference.StartsWith(ReferencePrefix, StringComparison.Ordinal)
            && IsPlain(externalReference[ReferencePrefix.Length..], MaxOrderNumberLength);
    }

    /// <summary>Tells whether a text is usable as a merchant code.</summary>
    /// <param name="merchantCode">The merchant code as saved; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for 1 to 64 letters, digits, dots, hyphens and underscores.</returns>
    public static bool IsMerchantCode(string? merchantCode)
    {
        return IsPlain(merchantCode, MaxMerchantCodeLength);
    }

    /// <summary>
    /// Tells whether a text is an error code as 2Checkout writes them: capital letters, digits and underscores only.
    /// Anything else is not kept, so a body that is not a plain code can never reach a message or a log.
    /// </summary>
    /// <param name="errorCode">The text read from the body of a failed call; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for 1 to 64 capital letters, digits and underscores.</returns>
    public static bool IsErrorCode(string? errorCode)
    {
        return !string.IsNullOrEmpty(errorCode)
            && errorCode.Length <= MaxErrorCodeLength
            && errorCode.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_');
    }

    /// <summary>
    /// Tells whether a text is a reference number of an order as 2Checkout writes them: digits only. A text that is not
    /// one is never put in a path or kept in the store.
    /// </summary>
    /// <param name="refNo">The text; may be <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for 1 to 20 digits.</returns>
    public static bool IsRefNo([NotNullWhen(true)] string? refNo)
    {
        return !string.IsNullOrEmpty(refNo) && refNo.Length <= MaxRefNoLength && refNo.All(char.IsAsciiDigit);
    }

    /// <summary>Tells whether a text is a plain word of at most a given length.</summary>
    /// <param name="value">The text; may be <see langword="null"/>.</param>
    /// <param name="maxLength">The longest allowed length.</param>
    /// <returns>
    /// <see langword="true"/> when the text is not empty, not longer than <paramref name="maxLength"/> and holds only
    /// ASCII letters, digits, dots, hyphens and underscores.
    /// </returns>
    private static bool IsPlain(string? value, int maxLength)
    {
        return !string.IsNullOrEmpty(value)
            && value.Length <= maxLength
            && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
    }
}
