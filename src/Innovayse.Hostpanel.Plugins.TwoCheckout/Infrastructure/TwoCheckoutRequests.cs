using System.Text.Json.Nodes;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure;

/// <summary>Builds the JSON bodies this plugin sends to 2Checkout.</summary>
internal static class TwoCheckoutRequests
{
    /// <summary>The comment of every refund; 2Checkout requires one and may show it to the payer.</summary>
    private const string RefundComment = "Refund issued by the merchant";

    /// <summary>Builds the body of a refund by amount.</summary>
    /// <param name="amount">
    /// The amount to refund, in whole currency units, in the currency the order was paid in.
    /// </param>
    /// <param name="reason">The refund reason, one of those defined in the 2Checkout account.</param>
    /// <returns>The JSON body.</returns>
    public static string Refund(decimal amount, string reason)
    {
        var body = new JsonObject
        {
            ["amount"] = amount,
            ["comment"] = RefundComment,
            ["reason"] = reason,
        };
        return body.ToJsonString();
    }
}
