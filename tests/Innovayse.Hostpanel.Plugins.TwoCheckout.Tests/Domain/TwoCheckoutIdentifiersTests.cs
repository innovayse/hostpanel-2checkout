using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>The external reference of a payment and the merchant code: plain words only.</summary>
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

    /// <summary>An order number that is empty, too long or holds a character that could change a URL or a query is refused.</summary>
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
        Assert.StartsWith("hostpanel-", TwoCheckoutIdentifiers.ExternalReferenceFor(new string('a', TwoCheckoutIdentifiers.MaxOrderNumberLength)), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => TwoCheckoutIdentifiers.ExternalReferenceFor(new string('a', TwoCheckoutIdentifiers.MaxOrderNumberLength + 1)));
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

    /// <summary>A missing, empty, spaced or quoted merchant code, which could break out of the authentication header, is refused.</summary>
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
        Assert.True(TwoCheckoutIdentifiers.IsMerchantCode(new string('a', TwoCheckoutIdentifiers.MaxMerchantCodeLength)));
        Assert.False(TwoCheckoutIdentifiers.IsMerchantCode(new string('a', TwoCheckoutIdentifiers.MaxMerchantCodeLength + 1)));
    }
}
