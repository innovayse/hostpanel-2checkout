using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Application;

/// <summary>
/// Tax. 2Checkout may add tax on top of the price in the link, and the plugin compares the order value without tax
/// (<c>NetDiscountedPrice</c>) with the host's invoice. The payer may therefore pay more than the invoice, the
/// difference is tax owed to the tax authority and not income of the merchant, and the plugin does not reconcile it.
/// These tests pin that behaviour, which the README states.
/// </summary>
public sealed class TwoCheckoutTaxTests
{
    /// <summary>Adds the gross price and the tax members, as 2Checkout writes them, to an order.</summary>
    /// <param name="order">The order JSON.</param>
    /// <param name="gross">The gross price as a JSON number.</param>
    /// <param name="tax">The tax as a JSON number.</param>
    /// <returns>The order JSON with the two members.</returns>
    private static string WithTax(string order, string gross, string tax)
    {
        return order[..^1] + $",\"GrossPrice\":{gross},\"Tax\":{tax}}}";
    }

    /// <summary>Reads the status of the sample payment when the search answers with one order.</summary>
    /// <param name="order">The order JSON.</param>
    /// <returns>The status the host gets.</returns>
    private static async Task<GatewayPaymentStatus> StatusAsync(string order)
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, TwoCheckoutSamples.List(order));
        return await harness.Gateway.GetStatusAsync(TwoCheckoutSamples.Reference, CancellationToken.None);
    }

    /// <summary>An order the payer paid with tax on top is paid for the net amount, which is what the invoice
    /// holds.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_OrderWithTaxOnTop_IsPaidForTheNetAmount()
    {
        var status = await StatusAsync(WithTax(TwoCheckoutSamples.Order(price: "10.50"), "12.60", "2.10"));

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(1050, status.AmountMinor);
    }

    /// <summary>An order whose net amount differs from the invoice is still reported with its own net amount, so the
    /// host refuses it; the tax cannot make a short payment look complete.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_GrossAmountDoesNotStandInForTheNetAmount()
    {
        var status = await StatusAsync(WithTax(TwoCheckoutSamples.Order(price: "9.00"), "10.50", "1.50"));

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(900, status.AmountMinor);
    }
}
