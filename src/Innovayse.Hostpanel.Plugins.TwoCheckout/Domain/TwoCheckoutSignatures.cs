using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// The keyed hashes this plugin computes: the signature of a buy link, made with the secret word, and the hash of
/// the API authentication header, made with the secret key. Both are HMAC-SHA256 written as lower-case hex, and both
/// serialize a value as its length in bytes followed by the value. They live here so no other place hashes anything,
/// and the secret never leaves the call that uses it. The two building blocks, the serialization and the HMAC, are
/// public because <see cref="TwoCheckoutIpnSignatures"/> builds the notification signatures from the same ones.
/// </summary>
internal static class TwoCheckoutSignatures
{
    /// <summary>Signs the parameters of a buy link.</summary>
    /// <param name="parameters">
    /// The parameters that require a signature, with the values exactly as they are sent, not URL encoded.
    /// </param>
    /// <param name="secretWord">The buy link secret word.</param>
    /// <returns>The 64 character signature.</returns>
    public static string ForBuyLink(IEnumerable<KeyValuePair<string, string>> parameters, string secretWord)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentException.ThrowIfNullOrEmpty(secretWord);

        var ordered = parameters.OrderBy(p => p.Key, StringComparer.Ordinal);
        return HmacHex(secretWord, string.Concat(ordered.Select(p => Serialize(p.Value))));
    }

    /// <summary>Computes the hash of the API authentication header.</summary>
    /// <param name="merchantCode">The merchant code, as sent in the header.</param>
    /// <param name="date">The request time in UTC as <c>yyyy-MM-dd HH:mm:ss</c>, as sent in the header.</param>
    /// <param name="secretKey">The API secret key.</param>
    /// <returns>The 64 character hash.</returns>
    public static string ForApi(string merchantCode, string date, string secretKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(merchantCode);
        ArgumentException.ThrowIfNullOrEmpty(date);
        ArgumentException.ThrowIfNullOrEmpty(secretKey);

        return HmacHex(secretKey, Serialize(merchantCode) + Serialize(date));
    }

    /// <summary>Writes a value as its length in UTF-8 bytes followed by the value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The serialized value, for example <c>3USD</c>.</returns>
    public static string Serialize(string value)
    {
        return Encoding.UTF8.GetByteCount(value).ToString(CultureInfo.InvariantCulture) + value;
    }

    /// <summary>Computes the HMAC-SHA256 of a message.</summary>
    /// <param name="key">The secret key.</param>
    /// <param name="message">The message.</param>
    /// <returns>The hash as lower-case hex.</returns>
    public static string HmacHex(string key, string message)
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(message));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
