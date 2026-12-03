using System.Globalization;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>What an order must be to count as the payment: the one place that decides it.</summary>
public sealed class TwoCheckoutExpectationTests
{
    /// <summary>The external reference the expectation is for.</summary>
    private const string Reference = "hostpanel-INV-1";

    /// <summary>The US dollar.</summary>
    private static readonly TwoCheckoutCurrency Dollars = TwoCheckoutCurrencies.FromAlpha("USD")
        ?? throw new InvalidOperationException("USD is missing.");

    /// <summary>Builds the expectation for the tests.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The expectation.</returns>
    private static TwoCheckoutExpectation Expect(TwoCheckoutMode mode = TwoCheckoutMode.Test)
    {
        return new TwoCheckoutExpectation(Reference, "TESTMERCH", mode, [Dollars]);
    }

    /// <summary>Builds an order that satisfies the test mode expectation.</summary>
    /// <returns>The order.</returns>
    private static TwoCheckoutOrder Good()
    {
        return new TwoCheckoutOrder("42", Reference, "COMPLETE", "TESTMERCH", "usd", 10.50m, true);
    }

    /// <summary>
    /// An order that is the one asked for, in the right merchant, mode and currency, with a usable amount, is trusted
    /// with its reference number and amount.
    /// </summary>
    [Fact]
    public void Trust_GoodOrder_ReturnsThePaidOrder()
    {
        var paid = Expect().Trust(Good());

        Assert.Equal(new TwoCheckoutPaidOrder("42", 1050, Dollars), paid);
    }

    /// <summary>
    /// The merchant code and the currency are compared without case, as 2Checkout writes the currency in lower case.
    /// </summary>
    [Fact]
    public void Trust_CaseOfMerchantAndCurrency_DoesNotMatter()
    {
        var order = Good() with { MerchantCode = "testmerch", Currency = "USD" };

        Assert.NotNull(Expect().Trust(order));
    }

    /// <summary>
    /// A live order is trusted in live mode and refused in test mode, and a test order the other way round.
    /// </summary>
    [Fact]
    public void Trust_TestFlagMustMatchTheMode()
    {
        var live = Good() with { TestOrder = false };

        Assert.Null(Expect(TwoCheckoutMode.Test).Trust(live));
        Assert.NotNull(Expect(TwoCheckoutMode.Live).Trust(live));
        Assert.Null(Expect(TwoCheckoutMode.Live).Trust(Good()));
    }

    /// <summary>A mode that is not defined is refused, never read as live.</summary>
    [Fact]
    public void Trust_UndefinedMode_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Expect((TwoCheckoutMode)99).Trust(Good()));
    }

    /// <summary>An order that does not say whether it is a test order is refused in both modes.</summary>
    [Fact]
    public void Trust_UnknownTestFlag_IsRefusedInBothModes()
    {
        var order = Good() with { TestOrder = null };

        Assert.Null(Expect(TwoCheckoutMode.Test).Trust(order));
        Assert.Null(Expect(TwoCheckoutMode.Live).Trust(order));
    }

    /// <summary>
    /// An order with no reference number, another reference, another merchant or another currency is refused.
    /// </summary>
    [Fact]
    public void Trust_WrongIdentity_IsRefused()
    {
        Assert.Null(Expect().Trust(Good() with { RefNo = null }));
        Assert.Null(Expect().Trust(Good() with { RefNo = string.Empty }));
        Assert.Null(Expect().Trust(Good() with { ExternalReference = "hostpanel-INV-2" }));
        Assert.Null(Expect().Trust(Good() with { ExternalReference = null }));
        Assert.Null(Expect().Trust(Good() with { MerchantCode = "OTHER" }));
        Assert.Null(Expect().Trust(Good() with { MerchantCode = null }));
        Assert.Null(Expect().Trust(Good() with { Currency = "eur" }));
        Assert.Null(Expect().Trust(Good() with { Currency = null }));
    }

    /// <summary>
    /// The reference is compared exactly, so a reference that differs only in case is another payment.
    /// </summary>
    [Fact]
    public void Trust_ReferenceCase_Matters()
    {
        Assert.Null(Expect().Trust(Good() with { ExternalReference = "HOSTPANEL-INV-1" }));
    }

    /// <summary>An order whose amount is missing, zero, negative or would need rounding is refused.</summary>
    /// <param name="amount">The amount as text, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("-10.50")]
    [InlineData("10.505")]
    public void Trust_UnusableAmount_IsRefused(string? amount)
    {
        var value = amount is null ? (decimal?)null : decimal.Parse(amount, CultureInfo.InvariantCulture);

        Assert.Null(Expect().Trust(Good() with { NetDiscountedPrice = value }));
    }
}
