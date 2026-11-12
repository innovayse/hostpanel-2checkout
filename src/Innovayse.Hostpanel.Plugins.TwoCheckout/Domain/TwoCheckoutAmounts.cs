using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// The conversion between the host's integer minor units and 2Checkout's decimal amounts. 2Checkout takes and reports
/// an amount in whole currency units with decimals (<c>10.50</c>), the host counts the smallest unit (<c>1050</c>). It
/// lives here so no other place formats or parses one. Neither direction rounds: an amount that does not fit the
/// currency's decimal places, or the range of a minor unit, reads as unusable.
/// </summary>
internal static class TwoCheckoutAmounts
{
    /// <summary>The base of the decimal places of an amount.</summary>
    private const int DecimalBase = 10;

    /// <summary>Converts an amount in minor units to the decimal number 2Checkout expects.</summary>
    /// <param name="amountMinor">The amount in the host's minor units; positive.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <returns>The amount in whole currency units, for example <c>10.5</c> for 1050 cents.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is zero or negative.</exception>
    public static decimal ToDecimal(long amountMinor, TwoCheckoutCurrency currency)
    {
        if (amountMinor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amountMinor), amountMinor, "An amount must be positive.");
        }

        return (decimal)amountMinor / Scale(currency);
    }

    /// <summary>
    /// Writes an amount in minor units as the text of a buy link price, with every decimal place of the currency.
    /// </summary>
    /// <param name="amountMinor">The amount in the host's minor units; positive.</param>
    /// <param name="currency">The currency of the amount.</param>
    /// <returns>The text, for example <c>10.50</c> for 1050 cents and <c>1050</c> for 1050 yen.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is zero or negative.</exception>
    public static string ToText(long amountMinor, TwoCheckoutCurrency currency)
    {
        var format = "F" + currency.Exponent.ToString(CultureInfo.InvariantCulture);
        return ToDecimal(amountMinor, currency).ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>Reads an amount 2Checkout reported back into minor units.</summary>
    /// <param name="amount">
    /// The amount in whole currency units; may be <see langword="null"/> when 2Checkout stated none.
    /// </param>
    /// <param name="currency">The currency of the amount.</param>
    /// <returns>
    /// The amount in minor units, or <see langword="null"/> when it is missing, is not above zero, has more decimal
    /// places than the currency, or is too large for a minor unit.
    /// </returns>
    public static long? ToMinor(decimal? amount, TwoCheckoutCurrency currency)
    {
        if (amount is not > 0)
        {
            return null;
        }

        var scale = Scale(currency);
        if (amount.Value > long.MaxValue / scale)
        {
            return null;
        }

        var scaled = amount.Value * scale;
        return scaled == decimal.Truncate(scaled) ? (long)scaled : null;
    }

    /// <summary>Gets how many minor units make one whole currency unit.</summary>
    /// <param name="currency">The currency.</param>
    /// <returns>The decimal base to the power of the currency's decimal places.</returns>
    private static long Scale(TwoCheckoutCurrency currency)
    {
        var scale = 1L;
        for (var place = 0; place < currency.Exponent; place++)
        {
            scale *= DecimalBase;
        }

        return scale;
    }
}
