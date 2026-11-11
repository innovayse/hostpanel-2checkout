using System.Globalization;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>
/// Synthetic 2Checkout answers and the routes they are served on. No real merchant, reference or payer data.
/// </summary>
internal static class TwoCheckoutSamples
{
    /// <summary>The path of the orders search.</summary>
    public const string OrdersPath = "/rest/6.0/orders/";

    /// <summary>The gateway order id, which is also the external reference, every sample refers to.</summary>
    public const string Reference = "hostpanel-INV-1001";

    /// <summary>The reference number of the sample order.</summary>
    public const string RefNo = "999001";

    /// <summary>Builds the instruction the host starts a payment with.</summary>
    /// <param name="orderNumber">The order number.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="returnUrl">The return address.</param>
    /// <param name="description">The description, or <see langword="null"/> for none.</param>
    /// <returns>The instruction.</returns>
    public static PaymentInstruction Instruction(
        string orderNumber = "INV-1001",
        long amountMinor = 1050,
        string returnUrl = "https://panel.example.test/invoices/1001",
        string? description = "Hosting plan")
    {
        return new PaymentInstruction(orderNumber, amountMinor, returnUrl, description, null);
    }

    /// <summary>Gets the path of the refund of an order.</summary>
    /// <param name="refNo">The reference number of the order.</param>
    /// <returns>The path.</returns>
    public static string RefundPath(string refNo)
    {
        return $"/rest/6.0/orders/{refNo}/refund/";
    }

    /// <summary>
    /// Builds one order as the orders search returns it. A <see langword="null"/> text or number leaves
    /// the member out.
    /// </summary>
    /// <param name="refNo">The reference number.</param>
    /// <param name="reference">The external reference.</param>
    /// <param name="status">The status word.</param>
    /// <param name="merchant">The merchant code.</param>
    /// <param name="currency">The currency, in the lower case 2Checkout uses.</param>
    /// <param name="price">The net discounted price as the JSON number text, for example <c>10.50</c>.</param>
    /// <param name="testOrder">Whether the order is a test order.</param>
    /// <returns>The JSON object.</returns>
    public static string Order(
        string? refNo = RefNo,
        string? reference = Reference,
        string? status = "COMPLETE",
        string? merchant = GatewayHarness.MerchantCode,
        string? currency = "usd",
        string? price = "10.50",
        bool? testOrder = true)
    {
        var members = new List<string>();
        AddText(members, "RefNo", refNo);
        AddText(members, "ExternalReference", reference);
        AddText(members, "Status", status);
        AddText(members, "MerchantCode", merchant);
        AddText(members, "Currency", currency);
        if (price is not null)
        {
            members.Add($"\"NetDiscountedPrice\":{price}");
        }

        if (testOrder is not null)
        {
            members.Add($"\"TestOrder\":{(testOrder.Value ? "true" : "false")}");
        }

        return "{" + string.Join(",", members) + "}";
    }

    /// <summary>Builds the answer of the orders search with a pagination that reports the orders listed.</summary>
    /// <param name="orders">The orders of the page, each one built with <see cref="Order"/>.</param>
    /// <returns>The JSON object.</returns>
    public static string List(params string[] orders)
    {
        return ListReporting(orders.Length, orders);
    }

    /// <summary>Builds the answer of the orders search with a pagination that reports a given total.</summary>
    /// <param name="count">The total number of matching orders the pagination reports.</param>
    /// <param name="orders">The orders of the page, each one built with <see cref="Order"/>.</param>
    /// <returns>The JSON object.</returns>
    public static string ListReporting(int count, params string[] orders)
    {
        var total = count.ToString(CultureInfo.InvariantCulture);
        var pagination = $"{{\"Page\":1,\"Limit\":{TwoCheckoutEndpoints.OrdersPerPage},\"Count\":{total}}}";
        return $"{{\"Items\":[{string.Join(",", orders)}],\"Pagination\":{pagination}}}";
    }

    /// <summary>Builds the answer of the orders search with no pagination at all.</summary>
    /// <param name="orders">The orders of the page, each one built with <see cref="Order"/>.</param>
    /// <returns>The JSON object.</returns>
    public static string ListWithoutPagination(params string[] orders)
    {
        return $"{{\"Items\":[{string.Join(",", orders)}]}}";
    }

    /// <summary>Builds a refund error body in the shape 2Checkout gives.</summary>
    /// <param name="code">The error code.</param>
    /// <param name="message">The free-text message, which the plugin must never repeat.</param>
    /// <returns>The JSON object.</returns>
    public static string Error(string code, string message)
    {
        return $"{{\"error_code\":\"{code}\",\"message\":\"{message}\"}}";
    }

    /// <summary>Adds a text member to a list of JSON members unless the text is <see langword="null"/>.</summary>
    /// <param name="members">The members built so far.</param>
    /// <param name="name">The member name.</param>
    /// <param name="value">The text.</param>
    private static void AddText(List<string> members, string name, string? value)
    {
        if (value is not null)
        {
            members.Add($"\"{name}\":\"{value}\"");
        }
    }
}
