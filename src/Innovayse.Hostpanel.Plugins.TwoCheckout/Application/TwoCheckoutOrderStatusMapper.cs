using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application;

/// <summary>
/// Turns the orders 2Checkout holds for a payment into the status the host understands. Every status handed to the
/// host is built here.
/// </summary>
internal static class TwoCheckoutOrderStatusMapper
{
    /// <summary>
    /// Maps the orders of a payment. The payment is paid only when exactly one order is complete and it checks out
    /// under the expectation, so a half-readable answer never pays an invoice; any other complete order, or more than
    /// one, keeps it pending. No order at all is pending: 2Checkout creates an order only when the payer submits the
    /// payment. Orders that were all canceled or reversed are declined, and every order that is not finished, or a
    /// status this plugin does not know, is pending.
    /// </summary>
    /// <param name="orders">The orders found under the external reference of the payment.</param>
    /// <param name="expectation">What an order must be to count as the payment.</param>
    /// <returns>The status for the host and what the orders meant.</returns>
    public static TwoCheckoutStatusReading Map(
        IReadOnlyList<TwoCheckoutOrder> orders,
        TwoCheckoutExpectation expectation)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(expectation);

        var complete = Complete(orders);
        if (complete.Count > 0)
        {
            var completeStatus = complete[0].Status;
            if (FindPaidOrder(orders, expectation) is { } paid)
            {
                var paidStatus = new GatewayPaymentStatus(
                    GatewayPaymentState.Paid,
                    paid.RefNo,
                    completeStatus,
                    paid.AmountMinor,
                    expectation.Currency.Numeric);
                return new TwoCheckoutStatusReading(paidStatus, false);
            }

            var pending = new GatewayPaymentStatus(GatewayPaymentState.Pending, null, completeStatus);
            return new TwoCheckoutStatusReading(pending, true);
        }

        var rawStatus = orders.Select(o => o.Status).LastOrDefault();
        var allFailed = orders.Count > 0
            && orders.All(o => StatusOf(o) is TwoCheckoutOrderStatus.Canceled or TwoCheckoutOrderStatus.Reversed);
        if (allFailed)
        {
            return Reading(GatewayPaymentState.Declined, rawStatus);
        }

        // Nothing paid yet, not finished, or a status this plugin does not know: the host keeps waiting.
        return Reading(GatewayPaymentState.Pending, rawStatus);
    }

    /// <summary>
    /// Finds the order a payment or a refund stands on: exactly one complete order among the orders of the payment,
    /// and one that the expectation trusts. This is the one place that decides it.
    /// </summary>
    /// <param name="orders">The orders found under the external reference of the payment.</param>
    /// <param name="expectation">What an order must be to count as the payment.</param>
    /// <returns>
    /// The paid order, or <see langword="null"/> when there is none, more than one, or the one does not check out.
    /// </returns>
    public static TwoCheckoutPaidOrder? FindPaidOrder(
        IReadOnlyList<TwoCheckoutOrder> orders,
        TwoCheckoutExpectation expectation)
    {
        var complete = Complete(orders);
        return complete.Count == 1 ? expectation.Trust(complete[0]) : null;
    }

    /// <summary>Picks the orders 2Checkout calls complete.</summary>
    /// <param name="orders">The orders.</param>
    /// <returns>The complete orders.</returns>
    private static List<TwoCheckoutOrder> Complete(IReadOnlyList<TwoCheckoutOrder> orders)
    {
        return orders.Where(o => StatusOf(o) == TwoCheckoutOrderStatus.Complete).ToList();
    }

    /// <summary>Reads the status word of an order.</summary>
    /// <param name="order">The order.</param>
    /// <returns>
    /// The status, or <see cref="TwoCheckoutOrderStatus.Unknown"/> for a word this plugin does not know.
    /// </returns>
    private static TwoCheckoutOrderStatus StatusOf(TwoCheckoutOrder order)
    {
        return TwoCheckoutWire.Parse(order.Status, TwoCheckoutOrderStatus.Unknown);
    }

    /// <summary>Builds a reading that hands the host no transaction id and no amount.</summary>
    /// <param name="state">The state for the host.</param>
    /// <param name="rawStatus">The raw status for diagnostics.</param>
    /// <returns>The reading.</returns>
    private static TwoCheckoutStatusReading Reading(GatewayPaymentState state, string? rawStatus)
    {
        return new TwoCheckoutStatusReading(new GatewayPaymentStatus(state, null, rawStatus), false);
    }
}
