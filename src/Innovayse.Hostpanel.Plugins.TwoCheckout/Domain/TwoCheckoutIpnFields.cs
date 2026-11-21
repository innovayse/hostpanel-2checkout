namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>The names of the form fields of an Instant Payment Notification the plugin reads or skips.</summary>
internal static class TwoCheckoutIpnFields
{
    /// <summary>The external reference the buy link set, which is the gateway order id.</summary>
    public const string ExternalReference = "REFNOEXT";

    /// <summary>The signature the notification is verified with: HMAC-SHA256 over the other fields.</summary>
    public const string SignatureSha256 = "SIGNATURE_SHA2_256";

    /// <summary>The SHA3-256 variant of the signature; never part of what is signed.</summary>
    public const string SignatureSha3 = "SIGNATURE_SHA3_256";

    /// <summary>The older MD5 signature, no longer used for validation; never part of what is signed.</summary>
    public const string LegacyHash = "HASH";

    /// <summary>The date of the notification as <c>yyyyMMddHHmmss</c>; part of the acknowledgement.</summary>
    public const string Date = "IPN_DATE";

    /// <summary>The ids of the products of the order; the first one is part of the acknowledgement.</summary>
    public const string ProductId = "IPN_PID[]";

    /// <summary>The names of the products of the order; the first one is part of the acknowledgement.</summary>
    public const string ProductName = "IPN_PNAME[]";

    /// <summary>Tells whether a field is one of the signatures, which never take part in what is signed.</summary>
    /// <param name="name">The name of the field.</param>
    /// <returns><see langword="true"/> for the three signature fields.</returns>
    public static bool IsSignature(string name)
    {
        return name is SignatureSha256 or SignatureSha3 or LegacyHash;
    }
}
