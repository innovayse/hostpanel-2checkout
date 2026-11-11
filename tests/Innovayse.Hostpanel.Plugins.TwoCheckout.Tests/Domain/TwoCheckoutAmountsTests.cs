using System.Globalization;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>
/// The conversion between minor units and 2Checkout's decimal amounts: exact to the minor unit, with no
/// rounding and no overflow.
/// </summary>
public sealed class TwoCheckoutAmountsTests
{
    /// <summary>A currency with two decimal places.</summary>
    private static readonly TwoCheckoutCurrency Dollars = TwoCheckoutCurrencies.FromAlpha("USD")
        ?? throw new InvalidOperationException("USD is missing.");

    /// <summary>A currency with no decimal places.</summary>
    private static readonly TwoCheckoutCurrency Yen = TwoCheckoutCurrencies.FromAlpha("JPY")
        ?? throw new InvalidOperationException("JPY is missing.");

    /// <summary>
    /// An amount is written with every decimal place of its currency, and a currency with none writes whole units.
    /// </summary>
    /// <param name="alpha">The currency code.</param>
    /// <param name="minor">The amount in minor units.</param>
    /// <param name="expected">The expected text.</param>
    [Theory]
    [InlineData("USD", 1050L, "10.50")]
    [InlineData("USD", 5L, "0.05")]
    [InlineData("USD", 100L, "1.00")]
    [InlineData("USD", 123456789L, "1234567.89")]
    [InlineData("EUR", 1L, "0.01")]
    [InlineData("JPY", 1050L, "1050")]
    [InlineData("JPY", 1L, "1")]
    public void ToText_WritesEveryDecimalPlaceOfTheCurrency(string alpha, long minor, string expected)
    {
        var currency = TwoCheckoutCurrencies.FromAlpha(alpha)
            ?? throw new InvalidOperationException(alpha + " is missing.");

        Assert.Equal(expected, TwoCheckoutAmounts.ToText(minor, currency));
    }

    /// <summary>The largest minor amount converts without overflow and without losing a digit.</summary>
    [Fact]
    public void ToText_LargestMinorAmount_KeepsEveryDigit()
    {
        Assert.Equal("92233720368547758.07", TwoCheckoutAmounts.ToText(long.MaxValue, Dollars));
    }

    /// <summary>A zero or negative amount is refused instead of being written.</summary>
    /// <param name="minor">The amount in minor units.</param>
    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void ToText_NotPositive_Throws(long minor)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TwoCheckoutAmounts.ToText(minor, Dollars));
    }

    /// <summary>The decimal number that goes into a refund body is the amount in whole units.</summary>
    [Fact]
    public void ToDecimal_ConvertsToWholeUnits()
    {
        Assert.Equal(10.5m, TwoCheckoutAmounts.ToDecimal(1050, Dollars));
        Assert.Equal(1050m, TwoCheckoutAmounts.ToDecimal(1050, Yen));
    }

    /// <summary>An amount 2Checkout reports is read back exactly when it fits the currency's decimal places.</summary>
    /// <param name="alpha">The currency code.</param>
    /// <param name="amount">The amount as text, parsed with the invariant culture.</param>
    /// <param name="expected">The expected minor units.</param>
    [Theory]
    [InlineData("USD", "10.5", 1050L)]
    [InlineData("USD", "10.50", 1050L)]
    [InlineData("USD", "10.500", 1050L)]
    [InlineData("USD", "0.01", 1L)]
    [InlineData("USD", "10", 1000L)]
    [InlineData("JPY", "1050", 1050L)]
    [InlineData("USD", "92233720368547758", 9223372036854775800L)]
    public void ToMinor_ExactAmount_IsConverted(string alpha, string amount, long expected)
    {
        var currency = TwoCheckoutCurrencies.FromAlpha(alpha)
            ?? throw new InvalidOperationException(alpha + " is missing.");

        var minor = TwoCheckoutAmounts.ToMinor(decimal.Parse(amount, CultureInfo.InvariantCulture), currency);

        Assert.Equal(expected, minor);
    }

    /// <summary>
    /// An amount that would have to be rounded, is not above zero, or is too large for a minor unit is
    /// never converted.
    /// </summary>
    /// <param name="alpha">The currency code.</param>
    /// <param name="amount">The amount as text, parsed with the invariant culture.</param>
    [Theory]
    [InlineData("USD", "10.505")]
    [InlineData("USD", "0.001")]
    [InlineData("JPY", "10.5")]
    [InlineData("USD", "0")]
    [InlineData("USD", "-1.00")]
    [InlineData("USD", "92233720368547759")]
    [InlineData("JPY", "9223372036854775808")]
    [InlineData("USD", "79228162514264337593543950335")]
    public void ToMinor_UnusableAmount_IsNull(string alpha, string amount)
    {
        var currency = TwoCheckoutCurrencies.FromAlpha(alpha)
            ?? throw new InvalidOperationException(alpha + " is missing.");

        var minor = TwoCheckoutAmounts.ToMinor(decimal.Parse(amount, CultureInfo.InvariantCulture), currency);

        Assert.Null(minor);
    }

    /// <summary>An amount 2Checkout did not state is not converted.</summary>
    [Fact]
    public void ToMinor_NoAmount_IsNull()
    {
        Assert.Null(TwoCheckoutAmounts.ToMinor(null, Dollars));
    }
}
