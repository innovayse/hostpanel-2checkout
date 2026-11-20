using System.Globalization;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure;

/// <summary>
/// The 2Checkout REST API 6.0 endpoints this plugin calls, from the Order and Refunds documentation.
/// </summary>
internal static class TwoCheckoutEndpoints
{
    /// <summary>The address of the REST API; one host serves test and real orders alike.</summary>
    public const string BaseAddress = "https://api.2checkout.com/rest/6.0";

    /// <summary>The collection of orders: search it with a GET.</summary>
    public const string Orders = "/orders/";

    /// <summary>
    /// How many days back the search looks. An assumption, not a documented limit. The orders search page,
    /// <c>docs.2checkout.com/api-reference/reference/order</c>, says the search returns only the last seven days unless
    /// a start date is given. The page "Refunding an order", under the use cases of the 2Checkout API documentation,
    /// says an order older than three months cannot be refunded. Three months are 89 to 92 days, so ninety days only
    /// approximates the refund window: a payment older than ninety days is no longer one this plugin acts on, and one a
    /// day or two short of the 2Checkout limit may be missed.
    /// </summary>
    public const int SearchDays = 90;

    /// <summary>
    /// The most orders one page of the search is asked to hold. An assumption: the <c>Limit</c> parameter is honoured
    /// up to this value (see the README, "Assumptions to verify in the test account").
    /// </summary>
    public const int OrdersPerPage = 100;

    /// <summary>The path and query of the cheapest authenticated call: the first order of the account.</summary>
    public const string CredentialsProbe = $"{Orders}?Limit=1";

    /// <summary>The format of the start date of the search.</summary>
    private const string SearchDateFormat = "yyyy-MM-dd";

    /// <summary>The <c>IncludeTestOrders</c> value that returns test orders only.</summary>
    private const string OnlyTestOrders = "ONLY";

    /// <summary>The <c>IncludeTestOrders</c> value that returns real orders only.</summary>
    private const string NoTestOrders = "NO";

    /// <summary>Gets the path and query that search the orders of one external reference and one mode.</summary>
    /// <param name="externalReference">The external reference; escaped so it can never change the query.</param>
    /// <param name="mode">Whether to ask for test orders or real ones.</param>
    /// <param name="now">The current time, from which the start date of the search is counted back.</param>
    /// <returns>The path with its query.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public static string OrderSearch(string externalReference, TwoCheckoutMode mode, DateTimeOffset now)
    {
        var testOrders = mode switch
        {
            TwoCheckoutMode.Test => OnlyTestOrders,
            TwoCheckoutMode.Live => NoTestOrders,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown 2Checkout mode."),
        };
        var start = now.UtcDateTime.AddDays(-SearchDays).ToString(SearchDateFormat, CultureInfo.InvariantCulture);
        var reference = Uri.EscapeDataString(externalReference);
        var filters = $"ExternalRefNo={reference}&IncludeTestOrders={testOrders}&StartDate={start}";
        return $"{Orders}?{filters}&Limit={OrdersPerPage}";
    }

    /// <summary>Gets the path of one order.</summary>
    /// <param name="refNo">
    /// The 2Checkout reference number of the order; escaped so it can never change the path.
    /// </param>
    /// <returns>The path.</returns>
    public static string Order(string refNo)
    {
        return $"{Orders}{Uri.EscapeDataString(refNo)}/";
    }

    /// <summary>Gets the path of the refund of one order.</summary>
    /// <param name="refNo">
    /// The 2Checkout reference number of the order; escaped so it can never change the path.
    /// </param>
    /// <returns>The path.</returns>
    public static string Refund(string refNo)
    {
        return $"{Orders}{Uri.EscapeDataString(refNo)}/refund/";
    }
}
