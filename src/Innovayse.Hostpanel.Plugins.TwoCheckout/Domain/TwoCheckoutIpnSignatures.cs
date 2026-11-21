using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// The signatures of an Instant Payment Notification, both made with the secret key of the API. The notification is
/// verified by the <c>SIGNATURE_SHA2_256</c> field, an HMAC-SHA256 over every other field in the order received, each
/// as its length followed by the value. The acknowledgement the plugin answers is a signed tag over the first product
/// id, the first product name, the notification date and the current time.
/// </summary>
internal static class TwoCheckoutIpnSignatures
{
    /// <summary>The format of the time in the acknowledgement, in UTC.</summary>
    private const string TimeFormat = "yyyyMMddHHmmss";

    /// <summary>Tells whether a notification carries the signature the secret key makes for it.</summary>
    /// <param name="form">The fields of the notification.</param>
    /// <param name="secretKey">The secret key of the API.</param>
    /// <returns>
    /// <see langword="true"/> when <c>SIGNATURE_SHA2_256</c> is present and equal to the signature of the other fields;
    /// a notification signed any other way, or not at all, is not verified.
    /// </returns>
    public static bool IsValid(TwoCheckoutIpnForm form, string secretKey)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentException.ThrowIfNullOrEmpty(secretKey);

        var received = form.First(TwoCheckoutIpnFields.SignatureSha256);
        if (string.IsNullOrEmpty(received))
        {
            return false;
        }

        var signed = form.Fields.Where(f => !TwoCheckoutIpnFields.IsSignature(f.Key));
        var expected = TwoCheckoutSignatures.HmacHex(
            secretKey, string.Concat(signed.Select(f => TwoCheckoutSignatures.Serialize(f.Value))));

        // Compared in constant time, so the answer does not tell how much of a guess was right.
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(received.ToLowerInvariant()));
    }

    /// <summary>Builds the acknowledgement 2Checkout waits for after a verified notification.</summary>
    /// <param name="form">The fields of the notification.</param>
    /// <param name="secretKey">The secret key of the API.</param>
    /// <param name="now">The current time.</param>
    /// <returns>The signed <c>sig</c> tag; a field the notification lacks counts as empty.</returns>
    public static string Acknowledgement(TwoCheckoutIpnForm form, string secretKey, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentException.ThrowIfNullOrEmpty(secretKey);

        var date = now.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture);
        var message = TwoCheckoutSignatures.Serialize(form.First(TwoCheckoutIpnFields.ProductId) ?? string.Empty)
            + TwoCheckoutSignatures.Serialize(form.First(TwoCheckoutIpnFields.ProductName) ?? string.Empty)
            + TwoCheckoutSignatures.Serialize(form.First(TwoCheckoutIpnFields.Date) ?? string.Empty)
            + TwoCheckoutSignatures.Serialize(date);
        return $"<sig algo=\"sha256\" date=\"{date}\">{TwoCheckoutSignatures.HmacHex(secretKey, message)}</sig>";
    }
}
