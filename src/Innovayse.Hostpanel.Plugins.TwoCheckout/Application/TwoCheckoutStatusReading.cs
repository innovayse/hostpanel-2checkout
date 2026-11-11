using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application;

/// <summary>
/// The orders of a payment read from 2Checkout: the status the host gets, and whether a complete order had
/// to be distrusted.
/// </summary>
/// <param name="Status">The status handed to the host.</param>
/// <param name="PaidAnswerUnusable">
/// <see langword="true"/> when 2Checkout calls an order complete but the answer does not check out (another merchant,
/// another reference, a test order in live mode or the reverse, an unknown currency, no usable amount) or more than
/// one order is complete, so it is not trusted as a payment and the caller logs a warning.
/// </param>
internal sealed record TwoCheckoutStatusReading(GatewayPaymentStatus Status, bool PaidAnswerUnusable);
