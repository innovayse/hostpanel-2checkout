namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// The currencies this plugin charges in, with the decimal places of each, which the amount conversion needs.
/// </summary>
internal static class TwoCheckoutCurrencies
{
    /// <summary>The decimal places of every currency except the ones listed with none.</summary>
    private const int CommonExponent = 2;

    /// <summary>The decimal places of a currency whose amounts are whole units, such as the yen.</summary>
    private const int NoDecimals = 0;

    /// <summary>
    /// Gets every currency the <c>currency</c> setting offers, in the order of their alphabetic codes.
    /// </summary>
    public static IReadOnlyList<TwoCheckoutCurrency> All { get; } =
    [
        new("AED", "784", CommonExponent),
        new("AUD", "036", CommonExponent),
        new("BRL", "986", CommonExponent),
        new("CAD", "124", CommonExponent),
        new("CHF", "756", CommonExponent),
        new("CNY", "156", CommonExponent),
        new("CZK", "203", CommonExponent),
        new("DKK", "208", CommonExponent),
        new("EUR", "978", CommonExponent),
        new("GBP", "826", CommonExponent),
        new("HKD", "344", CommonExponent),
        new("HUF", "348", CommonExponent),
        new("ILS", "376", CommonExponent),
        new("INR", "356", CommonExponent),
        new("JPY", "392", NoDecimals),
        new("MXN", "484", CommonExponent),
        new("MYR", "458", CommonExponent),
        new("NOK", "578", CommonExponent),
        new("NZD", "554", CommonExponent),
        new("PLN", "985", CommonExponent),
        new("RON", "946", CommonExponent),
        new("RUB", "643", CommonExponent),
        new("SEK", "752", CommonExponent),
        new("SGD", "702", CommonExponent),
        new("THB", "764", CommonExponent),
        new("TRY", "949", CommonExponent),
        new("TWD", "901", CommonExponent),
        new("UAH", "980", CommonExponent),
        new("USD", "840", CommonExponent),
        new("ZAR", "710", CommonExponent),
    ];

    /// <summary>Finds a currency by its alphabetic code.</summary>
    /// <param name="alpha">The code, in any case; may be <see langword="null"/>.</param>
    /// <returns>The currency, or <see langword="null"/> when this plugin does not charge in it.</returns>
    public static TwoCheckoutCurrency? FromAlpha(string? alpha)
    {
        return All.FirstOrDefault(c => string.Equals(c.Alpha, alpha, StringComparison.OrdinalIgnoreCase));
    }
}
