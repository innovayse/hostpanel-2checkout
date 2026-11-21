using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application;

/// <summary>
/// What one refund is made of, read from the host's instruction and the settings of this moment, so the refund flow
/// reads no setting itself.
/// </summary>
/// <param name="Expectation">What an order must be to count as the payment that is refunded.</param>
/// <param name="AmountMinor">The amount to refund, in minor units; above zero.</param>
/// <param name="Reason">The refund reason sent to 2Checkout, one of those defined in the account.</param>
/// <param name="ReleasedEntries">
/// The <c>refund_release_entries</c> setting, which lists the attempts an administrator released; may be
/// <see langword="null"/> when nothing is listed.
/// </param>
/// <param name="RefNo">
/// The reference number of the order the host recorded when the payment became paid (the transaction id of the refund
/// instruction), or <see langword="null"/> when the host holds none; the order is then found by the search.
/// </param>
internal sealed record TwoCheckoutRefundTerms(
    TwoCheckoutExpectation Expectation,
    long AmountMinor,
    string Reason,
    string? ReleasedEntries,
    string? RefNo = null);
