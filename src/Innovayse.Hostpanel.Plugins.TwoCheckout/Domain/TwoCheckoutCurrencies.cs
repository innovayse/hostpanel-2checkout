namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// The currencies this plugin charges in.
/// </summary>
internal static class TwoCheckoutCurrencies
{
    /// <summary>
    /// Gets every currency the <c>currency</c> setting offers, in the order of their alphabetic codes.
    /// </summary>
    public static IReadOnlyList<TwoCheckoutCurrency> All { get; } =
    [
        new("AED", "784"),
        new("AUD", "036"),
        new("BRL", "986"),
        new("CAD", "124"),
        new("CHF", "756"),
        new("CNY", "156"),
        new("CZK", "203"),
        new("DKK", "208"),
        new("EUR", "978"),
        new("GBP", "826"),
        new("HKD", "344"),
        new("HUF", "348"),
        new("ILS", "376"),
        new("INR", "356"),
        new("JPY", "392"),
        new("MXN", "484"),
        new("MYR", "458"),
        new("NOK", "578"),
        new("NZD", "554"),
        new("PLN", "985"),
        new("RON", "946"),
        new("RUB", "643"),
        new("SEK", "752"),
        new("SGD", "702"),
        new("THB", "764"),
        new("TRY", "949"),
        new("TWD", "901"),
        new("UAH", "980"),
        new("USD", "840"),
        new("ZAR", "710"),
    ];

    /// <summary>Finds a currency by its alphabetic code.</summary>
    /// <param name="alpha">The code, in any case; may be <see langword="null"/>.</param>
    /// <returns>The currency, or <see langword="null"/> when this plugin does not charge in it.</returns>
    public static TwoCheckoutCurrency? FromAlpha(string? alpha)
    {
        return All.FirstOrDefault(c => string.Equals(c.Alpha, alpha, StringComparison.OrdinalIgnoreCase));
    }
}
