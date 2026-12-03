using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application;

/// <summary>
/// Finds the order a payment stands on, for the status and for a refund alike: the search of 2Checkout's orders first,
/// and, when the search finds no order at all, the order the plugin saw the payment paid under, read by its reference
/// number. The second way is what reaches a payment older than the lookback of the search. Every order, however it was
/// found, is judged by <see cref="TwoCheckoutOrderStatusMapper"/> under the same expectation.
/// </summary>
internal sealed class TwoCheckoutPaidOrders
{
    /// <summary>Keeps the reference number of the order of each paid payment.</summary>
    private readonly TwoCheckoutOrderLedger _ledger;

    /// <summary>Structured logger; payer data and bodies are never logged.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="TwoCheckoutPaidOrders"/> class.</summary>
    /// <param name="ledger">Keeps the reference number of the order of each paid payment.</param>
    /// <param name="logger">Structured logger.</param>
    public TwoCheckoutPaidOrders(TwoCheckoutOrderLedger ledger, ILogger logger)
    {
        _ledger = ledger;
        _logger = logger;
    }

    /// <summary>
    /// Reads the status of a payment. A payment found paid has the reference number of its order kept, so a later read
    /// does not depend on how far back the search reaches. A payment kept as paid whose orders now read as canceled or
    /// reversed is reported as <see cref="GatewayPaymentState.Reversed"/>.
    /// </summary>
    /// <param name="client">The client of 2Checkout.</param>
    /// <param name="expectation">What an order must be to count as the payment.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The status for the host and what the orders meant.</returns>
    /// <exception cref="Exceptions.TwoCheckoutApiException">
    /// 2Checkout refused a call or could not be reached.
    /// </exception>
    public async Task<TwoCheckoutStatusReading> ReadAsync(
        ITwoCheckoutApi client, TwoCheckoutExpectation expectation, CancellationToken ct)
    {
        var orders = await SearchWithKeptOrderAsync(client, expectation, ct);
        var reading = TwoCheckoutOrderStatusMapper.Map(orders, expectation);
        if (reading is { Status: { State: GatewayPaymentState.Paid, TransactionId: { } refNo } })
        {
            await KeepAsync(expectation.ExternalReference, refNo, ct);
        }

        // The orders now read as canceled or reversed. When an earlier read saw this payment paid, 2Checkout took the
        // payment back (a fraud review or a late failure) rather than never completing it, which is a reversal.
        if (reading.Status.State == GatewayPaymentState.Declined
            && await _ledger.FindAsync(expectation.ExternalReference, ct) is not null)
        {
            var reversed = new GatewayPaymentStatus(GatewayPaymentState.Reversed, null, reading.Status.RawStatus);
            return reading with { Status = reversed };
        }

        return reading;
    }

    /// <summary>
    /// Finds the one complete order of a payment that checks out, which is the order a refund goes to. With the
    /// reference number the host recorded for the payment, the order is read by that number and the search is not
    /// made; without it, or with a text that is not a reference number, the search and the kept order find it. Either
    /// way the order is judged by the same checks.
    /// </summary>
    /// <param name="client">The client of 2Checkout.</param>
    /// <param name="expectation">What an order must be to count as the payment.</param>
    /// <param name="refNo">
    /// The reference number the host recorded when the payment became paid, or <see langword="null"/> when it holds
    /// none.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The paid order, or <see langword="null"/> when the payment has none that checks out.</returns>
    /// <exception cref="Exceptions.TwoCheckoutApiException">
    /// 2Checkout refused a call or could not be reached.
    /// </exception>
    public async Task<TwoCheckoutPaidOrder?> FindAsync(
        ITwoCheckoutApi client, TwoCheckoutExpectation expectation, string? refNo, CancellationToken ct)
    {
        var orders = TwoCheckoutIdentifiers.IsRefNo(refNo)
            ? await ReadByNumberAsync(client, refNo, expectation, ct)
            : await SearchWithKeptOrderAsync(client, expectation, ct);
        return TwoCheckoutOrderStatusMapper.FindPaidOrder(orders, expectation);
    }

    /// <summary>
    /// Searches the orders of a payment. When the search finds none, the order kept for the payment is read by its
    /// number, and only an order that carries that number and the payment's reference stands in for the search.
    /// </summary>
    /// <param name="client">The client of 2Checkout.</param>
    /// <param name="expectation">What an order must be to count as the payment.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The orders of the payment; empty when there is none.</returns>
    private async Task<IReadOnlyList<TwoCheckoutOrder>> SearchWithKeptOrderAsync(
        ITwoCheckoutApi client, TwoCheckoutExpectation expectation, CancellationToken ct)
    {
        var orders = await client.FindOrdersAsync(expectation.ExternalReference, expectation.Mode, ct);
        if (orders.Count > 0 || await _ledger.FindAsync(expectation.ExternalReference, ct) is not { } refNo)
        {
            return orders;
        }

        return await ReadByNumberAsync(client, refNo, expectation, ct);
    }

    /// <summary>
    /// Reads one order by its reference number. Only an order that carries that number and the payment's external
    /// reference counts as the payment's order, so a number that points at another order finds nothing.
    /// </summary>
    /// <param name="client">The client of 2Checkout.</param>
    /// <param name="refNo">The reference number of the order; a valid one.</param>
    /// <param name="expectation">What an order must be to count as the payment.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order alone; empty when 2Checkout does not know it or it is not the payment's order.</returns>
    private static async Task<IReadOnlyList<TwoCheckoutOrder>> ReadByNumberAsync(
        ITwoCheckoutApi client, string refNo, TwoCheckoutExpectation expectation, CancellationToken ct)
    {
        var order = await client.GetOrderAsync(refNo, ct);
        return order is not null
            && string.Equals(order.RefNo, refNo, StringComparison.Ordinal)
            && string.Equals(order.ExternalReference, expectation.ExternalReference, StringComparison.Ordinal)
                ? [order]
                : [];
    }

    /// <summary>
    /// Keeps the reference number of a paid order. A store that is full does not stop the status from being read: the
    /// payment is paid whether or not the number is kept, and the next read tries again.
    /// </summary>
    /// <param name="externalReference">The external reference of the payment.</param>
    /// <param name="refNo">The reference number of the paid order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the number is kept or the store refused it.</returns>
    private async Task KeepAsync(string externalReference, string refNo, CancellationToken ct)
    {
        if (!TwoCheckoutIdentifiers.IsRefNo(refNo)
            || string.Equals(await _ledger.FindAsync(externalReference, ct), refNo, StringComparison.Ordinal))
        {
            return;
        }

        try
        {
            await _ledger.RememberAsync(externalReference, refNo, ct);
        }
        catch (PluginStoreQuotaException)
        {
            _logger.LogWarning(
                "The plugin store is full, so the order of payment {Reference} was not kept", externalReference);
        }
    }
}
