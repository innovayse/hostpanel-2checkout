using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Interfaces;

/// <summary>
/// The calls this plugin makes to 2Checkout. The application layer depends on this port, never on the HTTP client
/// behind it.
/// </summary>
internal interface ITwoCheckoutApi
{
    /// <summary>
    /// Finds the orders that carry an external reference. 2Checkout creates an order only when the payer submits the
    /// payment, so an empty list means nobody paid yet. Only the orders of the given mode are asked for.
    /// </summary>
    /// <param name="externalReference">The external reference the buy link set.</param>
    /// <param name="mode">Whether to look among test orders or real ones.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The orders; empty when none exists.</returns>
    Task<IReadOnlyList<TwoCheckoutOrder>> FindOrdersAsync(
        string externalReference,
        TwoCheckoutMode mode,
        CancellationToken ct);

    /// <summary>
    /// Reads one order by its reference number. Unlike the search it does not stop at the lookback of the search, so it
    /// finds an order the plugin saw paid long ago.
    /// </summary>
    /// <param name="refNo">The 2Checkout reference number of the order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order, or <see langword="null"/> when 2Checkout does not know that reference number.</returns>
    Task<TwoCheckoutOrder?> GetOrderAsync(string refNo, CancellationToken ct);

    /// <summary>
    /// Makes the cheapest authenticated call there is (the first order of the account) to learn whether the merchant
    /// code and the secret key are accepted.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when 2Checkout accepted the credentials.</returns>
    Task CheckCredentialsAsync(CancellationToken ct);

    /// <summary>
    /// Refunds part or all of a completed order. 2Checkout answers with a bare confirmation and no refund id.
    /// </summary>
    /// <param name="refNo">The 2Checkout reference number of the order.</param>
    /// <param name="amountMinor">The amount to refund, in minor units; positive.</param>
    /// <param name="currency">The currency of the order, which the refund amount is in.</param>
    /// <param name="reason">The refund reason, one of those defined in the 2Checkout account.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when 2Checkout registered the refund.</returns>
    Task RefundOrderAsync(
        string refNo,
        long amountMinor,
        TwoCheckoutCurrency currency,
        string reason,
        CancellationToken ct);
}
