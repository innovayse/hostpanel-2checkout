namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>One currency this plugin charges in.</summary>
/// <param name="Alpha">The alphabetic ISO 4217 code 2Checkout uses, for example <c>USD</c>.</param>
/// <param name="Numeric">The ISO 4217 numeric code the host uses, for example <c>840</c>.</param>
/// <param name="Exponent">The number of decimal places of the currency's amounts: 2 for dollars, 0 for yen.</param>
internal sealed record TwoCheckoutCurrency(string Alpha, string Numeric, int Exponent);
