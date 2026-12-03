using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// What an order must be to count as the payment the host asked about, under the settings of this moment. This is the
/// one place that decides it, for the status and for a refund alike.
/// </summary>
/// <param name="ExternalReference">The external reference the payment was started with; the gateway order id.</param>
/// <param name="MerchantCode">The merchant code in the settings.</param>
/// <param name="Mode">The mode in the settings.</param>
/// <param name="Currencies">
/// The currencies the order may have been paid in: every currency the plugin accepts for a status read, or the one
/// currency the refunded payment was charged in. Never empty.
/// </param>
internal sealed record TwoCheckoutExpectation(
    string ExternalReference,
    string MerchantCode,
    TwoCheckoutMode Mode,
    IReadOnlyList<TwoCheckoutCurrency> Currencies)
{
    /// <summary>
    /// Checks an order against the expectation: it has a reference number, carries the requested external reference,
    /// belongs to the configured merchant, is a test order exactly when the mode is test (an order that does not say is
    /// refused), was paid in one of the expected currencies, and its value is a positive amount that fits it exactly.
    /// </summary>
    /// <param name="order">The order as 2Checkout reports it.</param>
    /// <returns>The order as a paid order when everything checks out, otherwise <see langword="null"/>.</returns>
    public TwoCheckoutPaidOrder? Trust(TwoCheckoutOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (order.RefNo is not { Length: > 0 } refNo)
        {
            return null;
        }

        var belongsHere = string.Equals(order.ExternalReference, ExternalReference, StringComparison.Ordinal)
            && string.Equals(order.MerchantCode, MerchantCode, StringComparison.OrdinalIgnoreCase)
            && order.TestOrder == TwoCheckoutModes.IsTest(Mode);
        var currency = Currencies.FirstOrDefault(
            c => string.Equals(order.Currency, c.Alpha, StringComparison.OrdinalIgnoreCase));
        if (!belongsHere || currency is null)
        {
            return null;
        }

        return TwoCheckoutAmounts.ToMinor(order.NetDiscountedPrice, currency) is { } amount
            ? new TwoCheckoutPaidOrder(refNo, amount, currency)
            : null;
    }
}
