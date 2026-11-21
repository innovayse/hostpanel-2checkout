using System.Security.Cryptography;
using System.Text;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>
/// The signature of an Instant Payment Notification and the acknowledgement that answers it. Both are HMAC-SHA256 over
/// the values, each as its length followed by the value, so the tests compute them independently of the plugin.
/// </summary>
public sealed class TwoCheckoutIpnSignaturesTests
{
    /// <summary>The secret key the tests sign with.</summary>
    private const string SecretKey = "secret-key-test-VALUE";

    /// <summary>Computes the HMAC-SHA256 of the length prefixed values, as lower case hex.</summary>
    /// <param name="key">The secret key.</param>
    /// <param name="values">The values, in order.</param>
    /// <returns>The signature.</returns>
    private static string Sign(string key, params string[] values)
    {
        var message = string.Concat(values.Select(v => Encoding.UTF8.GetByteCount(v) + v));
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(message));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>Builds the form of a notification from a body text.</summary>
    /// <param name="body">The form encoded body.</param>
    /// <returns>The form.</returns>
    private static TwoCheckoutIpnForm FormOf(string body)
    {
        return TwoCheckoutIpnForm.Parse(Encoding.UTF8.GetBytes(body));
    }

    /// <summary>A notification signed over its other fields, in the order received, is verified.</summary>
    [Fact]
    public void IsValid_NotificationSignedByTheKey_IsVerified()
    {
        var signature = Sign(SecretKey, "999001", "hostpanel-INV-1001", "COMPLETE", "Hosting plan", "");
        var form = FormOf(
            "REFNO=999001&REFNOEXT=hostpanel-INV-1001&ORDERSTATUS=COMPLETE&IPN_PNAME%5B%5D=Hosting+plan&EMPTY="
            + $"&SIGNATURE_SHA2_256={signature}&SIGNATURE_SHA3_256=ignored&HASH=ignored");

        Assert.True(TwoCheckoutIpnSignatures.IsValid(form, SecretKey));
    }

    /// <summary>The comparison does not depend on the case of the received signature.</summary>
    [Fact]
    public void IsValid_UpperCaseSignature_IsVerified()
    {
        var signature = Sign(SecretKey, "999001").ToUpperInvariant();
        var form = FormOf($"REFNO=999001&SIGNATURE_SHA2_256={signature}");

        Assert.True(TwoCheckoutIpnSignatures.IsValid(form, SecretKey));
    }

    /// <summary>A notification signed with another key is not verified.</summary>
    [Fact]
    public void IsValid_NotificationSignedByAnotherKey_IsRefused()
    {
        var form = FormOf($"REFNO=999001&SIGNATURE_SHA2_256={Sign("another-key", "999001")}");

        Assert.False(TwoCheckoutIpnSignatures.IsValid(form, SecretKey));
    }

    /// <summary>A field changed after signing, such as the order status, fails the check.</summary>
    [Fact]
    public void IsValid_FieldChangedAfterSigning_IsRefused()
    {
        var signature = Sign(SecretKey, "999001", "PENDING");
        var form = FormOf($"REFNO=999001&ORDERSTATUS=COMPLETE&SIGNATURE_SHA2_256={signature}");

        Assert.False(TwoCheckoutIpnSignatures.IsValid(form, SecretKey));
    }

    /// <summary>A field added after signing fails the check, because the signature covers every other field.</summary>
    [Fact]
    public void IsValid_FieldAddedAfterSigning_IsRefused()
    {
        var signature = Sign(SecretKey, "999001");
        var form = FormOf($"REFNO=999001&REFNOEXT=hostpanel-INV-1&SIGNATURE_SHA2_256={signature}");

        Assert.False(TwoCheckoutIpnSignatures.IsValid(form, SecretKey));
    }

    /// <summary>The order of the values is part of what is signed, so reordered fields fail the check.</summary>
    [Fact]
    public void IsValid_FieldsInAnotherOrder_IsRefused()
    {
        var signature = Sign(SecretKey, "999001", "COMPLETE");
        var form = FormOf($"ORDERSTATUS=COMPLETE&REFNO=999001&SIGNATURE_SHA2_256={signature}");

        Assert.False(TwoCheckoutIpnSignatures.IsValid(form, SecretKey));
    }

    /// <summary>A notification with no <c>SIGNATURE_SHA2_256</c> is not verified, whatever else it carries.</summary>
    /// <param name="body">The body of the notification.</param>
    [Theory]
    [InlineData("REFNO=999001")]
    [InlineData("REFNO=999001&SIGNATURE_SHA2_256=")]
    [InlineData("REFNO=999001&HASH=0123456789abcdef0123456789abcdef")]
    [InlineData("REFNO=999001&SIGNATURE_SHA3_256=0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    [InlineData("")]
    public void IsValid_WithoutTheSha256Signature_IsRefused(string body)
    {
        Assert.False(TwoCheckoutIpnSignatures.IsValid(FormOf(body), SecretKey));
    }

    /// <summary>The documented test vector of the acknowledgement gives the documented hash.</summary>
    [Fact]
    public void Acknowledgement_DocumentedSample_GivesTheDocumentedHash()
    {
        var form = FormOf("IPN_PID%5B%5D=1&IPN_PNAME%5B%5D=Software+program&IPN_DATE=20050303123434");
        var now = new DateTimeOffset(2005, 3, 3, 12, 34, 34, TimeSpan.Zero);

        var tag = TwoCheckoutIpnSignatures.Acknowledgement(form, "test", now);

        Assert.Equal(
            "<sig algo=\"sha256\" date=\"20050303123434\">"
            + "7efee0c4b7b129f9b96ab279366c1ded92578d947596fb639060d1796ac431b3</sig>",
            tag);
    }

    /// <summary>The acknowledgement takes the first product; a field the notification lacks counts as empty.</summary>
    [Fact]
    public void Acknowledgement_FirstProductAndMissingFields_AreSignedAsSent()
    {
        var form = FormOf("IPN_PID%5B%5D=7&IPN_PID%5B%5D=8&IPN_PNAME%5B%5D=First&IPN_PNAME%5B%5D=Second");
        var now = new DateTimeOffset(2026, 11, 12, 10, 20, 30, TimeSpan.Zero);

        var tag = TwoCheckoutIpnSignatures.Acknowledgement(form, SecretKey, now);

        var expected = Sign(SecretKey, "7", "First", "", "20261112102030");
        Assert.Equal($"<sig algo=\"sha256\" date=\"20261112102030\">{expected}</sig>", tag);
    }

    /// <summary>The time of the acknowledgement is in UTC, whatever the offset of the clock.</summary>
    [Fact]
    public void Acknowledgement_TimeWithAnOffset_IsWrittenInUtc()
    {
        var form = FormOf("IPN_DATE=1");
        var now = new DateTimeOffset(2026, 11, 12, 13, 20, 30, TimeSpan.FromHours(3));

        var tag = TwoCheckoutIpnSignatures.Acknowledgement(form, SecretKey, now);

        Assert.Contains("date=\"20261112102030\"", tag, StringComparison.Ordinal);
    }
}
