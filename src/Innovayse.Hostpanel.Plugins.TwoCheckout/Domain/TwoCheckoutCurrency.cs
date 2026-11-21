namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// One currency this plugin charges in. The decimal places of its amounts come from
/// <c>PluginMoney.GetMinorUnitDigits</c> for the numeric code.
/// </summary>
/// <param name="Alpha">The alphabetic ISO 4217 code 2Checkout uses, for example <c>USD</c>.</param>
/// <param name="Numeric">The ISO 4217 numeric code the host uses, for example <c>840</c>.</param>
internal sealed record TwoCheckoutCurrency(string Alpha, string Numeric);
