namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// An order that checks out as the payment the host asked about: the one to report as paid and to refund against.
/// </summary>
/// <param name="RefNo">The 2Checkout reference number of the order.</param>
/// <param name="AmountMinor">The amount the order is worth, in minor units; always above zero.</param>
internal sealed record TwoCheckoutPaidOrder(string RefNo, long AmountMinor);
