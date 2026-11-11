namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;

/// <summary>
/// The names of the calls this plugin makes to 2Checkout, as they appear in a failure message and a log line.
/// </summary>
internal static class TwoCheckoutOperations
{
    /// <summary>Searching the orders that carry an external reference.</summary>
    public const string FindOrders = "find orders";

    /// <summary>Refunding an order.</summary>
    public const string RefundOrder = "refund order";
}
