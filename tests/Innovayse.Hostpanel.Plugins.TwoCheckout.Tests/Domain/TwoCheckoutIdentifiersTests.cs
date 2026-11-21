using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>The external reference of a payment, the merchant code and the error code: plain words only.</summary>
public sealed class TwoCheckoutIdentifiersTests
{
    /// <summary>An order number becomes the external reference with the prefix in front.</summary>
    /// <param name="orderNumber">The order number.</param>
    [Theory]
    [InlineData("INV-1001")]
    [InlineData("inv_1001.a")]
    [InlineData("7")]
    public void ExternalReferenceFor_PlainOrderNumber_AddsThePrefix(string orderNumber)
    {
        Assert.Equal("hostpanel-" + orderNumber, TwoCheckoutIdentifiers.ExternalReferenceFor(orderNumber));
    }

    /// <summary>
    /// An order number that is empty, too long or holds a character that could change a URL or a query is refused.
    /// </summary>
    /// <param name="orderNumber">The order number.</param>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("INV 1")]
    [InlineData("INV/1")]
    [InlineData("INV&1")]
    [InlineData("INV;1")]
    [InlineData("INV\"1")]
    [InlineData("ИНВ-1")]
    public void ExternalReferenceFor_UnusableOrderNumber_Throws(string orderNumber)
    {
        Assert.Throws<ArgumentException>(() => TwoCheckoutIdentifiers.ExternalReferenceFor(orderNumber));
    }

    /// <summary>An order number of the longest allowed length is accepted and one character more is refused.</summary>
    [Fact]
    public void ExternalReferenceFor_LengthLimit_IsEnforced()
    {
        var longest = new string('a', TwoCheckoutIdentifiers.MaxOrderNumberLength);
        var tooLong = new string('a', TwoCheckoutIdentifiers.MaxOrderNumberLength + 1);

        Assert.StartsWith("hostpanel-", TwoCheckoutIdentifiers.ExternalReferenceFor(longest), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => TwoCheckoutIdentifiers.ExternalReferenceFor(tooLong));
    }

    /// <summary>A merchant code of plain characters is accepted.</summary>
    /// <param name="merchantCode">The merchant code.</param>
    [Theory]
    [InlineData("TESTMERCH")]
    [InlineData("a-b_c.1")]
    public void IsMerchantCode_PlainWord_IsAccepted(string merchantCode)
    {
        Assert.True(TwoCheckoutIdentifiers.IsMerchantCode(merchantCode));
    }

    /// <summary>
    /// A blank, spaced or quoted merchant code, which could break out of the authentication header, is refused.
    /// </summary>
    /// <param name="merchantCode">The merchant code.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("A B")]
    [InlineData("A\"B")]
    [InlineData("A,B")]
    [InlineData("A\r\nB")]
    public void IsMerchantCode_AnythingElse_IsRefused(string? merchantCode)
    {
        Assert.False(TwoCheckoutIdentifiers.IsMerchantCode(merchantCode));
    }

    /// <summary>A merchant code over the length limit is refused.</summary>
    [Fact]
    public void IsMerchantCode_TooLong_IsRefused()
    {
        var longest = new string('a', TwoCheckoutIdentifiers.MaxMerchantCodeLength);
        var tooLong = new string('a', TwoCheckoutIdentifiers.MaxMerchantCodeLength + 1);

        Assert.True(TwoCheckoutIdentifiers.IsMerchantCode(longest));
        Assert.False(TwoCheckoutIdentifiers.IsMerchantCode(tooLong));
    }

    /// <summary>An error code of capital letters, digits and underscores is accepted.</summary>
    /// <param name="errorCode">The error code.</param>
    [Theory]
    [InlineData("INVALID_CUSTOMER")]
    [InlineData("E404")]
    [InlineData("A")]
    public void IsErrorCode_PlainCode_IsAccepted(string errorCode)
    {
        Assert.True(TwoCheckoutIdentifiers.IsErrorCode(errorCode));
    }

    /// <summary>
    /// Anything that is not a plain code, a secret or a sentence included, is refused, so it can never reach a message.
    /// </summary>
    /// <param name="errorCode">The text read from the body of a failed call.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("invalid_customer")]
    [InlineData("INVALID CUSTOMER")]
    [InlineData("INVALID-CUSTOMER")]
    [InlineData("secret-key-test-VALUE")]
    [InlineData("A\nB")]
    public void IsErrorCode_AnythingElse_IsRefused(string? errorCode)
    {
        Assert.False(TwoCheckoutIdentifiers.IsErrorCode(errorCode));
    }

    /// <summary>An error code over the length limit is refused.</summary>
    [Fact]
    public void IsErrorCode_TooLong_IsRefused()
    {
        var longest = new string('A', TwoCheckoutIdentifiers.MaxErrorCodeLength);
        var tooLong = new string('A', TwoCheckoutIdentifiers.MaxErrorCodeLength + 1);

        Assert.True(TwoCheckoutIdentifiers.IsErrorCode(longest));
        Assert.False(TwoCheckoutIdentifiers.IsErrorCode(tooLong));
    }

    /// <summary>A reference number of digits only is accepted, up to the longest length.</summary>
    /// <param name="refNo">The reference number.</param>
    [Theory]
    [InlineData("1")]
    [InlineData("999001")]
    [InlineData("12345678901234567890")]
    public void IsRefNo_Digits_IsTrue(string refNo)
    {
        Assert.True(TwoCheckoutIdentifiers.IsRefNo(refNo));
    }

    /// <summary>A text that is empty, too long or holds anything but digits is not a reference number.</summary>
    /// <param name="refNo">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12 3")]
    [InlineData("../refund")]
    [InlineData("12a")]
    [InlineData("-1")]
    [InlineData("123456789012345678901")]
    public void IsRefNo_AnythingElse_IsFalse(string? refNo)
    {
        Assert.False(TwoCheckoutIdentifiers.IsRefNo(refNo));
    }

    /// <summary>The reference this plugin builds from an order number is recognised as one of its own.</summary>
    /// <param name="reference">The reference.</param>
    [Theory]
    [InlineData("hostpanel-INV-1001")]
    [InlineData("hostpanel-1")]
    [InlineData("hostpanel-a.b_c-d")]
    public void IsExternalReference_BuiltByThePlugin_IsTrue(string reference)
    {
        Assert.True(TwoCheckoutIdentifiers.IsExternalReference(reference));
        Assert.Equal(reference, TwoCheckoutIdentifiers.ExternalReferenceFor(reference["hostpanel-".Length..]));
    }

    /// <summary>
    /// A reference of another system, one without an order number, a long one or one with a character that is not
    /// plain is not one of this plugin's.
    /// </summary>
    /// <param name="reference">The reference.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hostpanel-")]
    [InlineData("other-INV-1")]
    [InlineData("HOSTPANEL-INV-1")]
    [InlineData("hostpanel-INV 1")]
    [InlineData("hostpanel-INV/1")]
    public void IsExternalReference_AnythingElse_IsFalse(string? reference)
    {
        Assert.False(TwoCheckoutIdentifiers.IsExternalReference(reference));
    }

    /// <summary>An order number over the longest length makes the reference too long to be the plugin's.</summary>
    [Fact]
    public void IsExternalReference_OrderNumberTooLong_IsFalse()
    {
        var number = new string('1', TwoCheckoutIdentifiers.MaxOrderNumberLength);
        var longest = TwoCheckoutIdentifiers.ReferencePrefix + number;

        Assert.True(TwoCheckoutIdentifiers.IsExternalReference(longest));
        Assert.False(TwoCheckoutIdentifiers.IsExternalReference(longest + "1"));
    }
}
