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

    /// <summary>Reading one order by its reference number.</summary>
    public const string GetOrder = "get order";

    /// <summary>Checking that the merchant code and the secret key are accepted.</summary>
    public const string CheckCredentials = "check credentials";
}
