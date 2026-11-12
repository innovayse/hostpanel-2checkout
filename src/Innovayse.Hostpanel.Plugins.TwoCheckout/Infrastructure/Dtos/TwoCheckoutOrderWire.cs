using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure.Dtos;

/// <summary>
/// An order as the orders search of the REST API 6.0 returns it. Only the members this plugin reads are listed.
/// </summary>
/// <param name="RefNo">The reference number of the order.</param>
/// <param name="ExternalReference">The external reference the buy link set.</param>
/// <param name="Status">The status word, for example <c>COMPLETE</c>.</param>
/// <param name="MerchantCode">The merchant account of the order.</param>
/// <param name="Currency">The currency the payer paid in.</param>
/// <param name="NetDiscountedPrice">The order value excluding tax and after discounts, as a JSON number.</param>
/// <param name="TestOrder">Whether the order is a test order.</param>
internal sealed record TwoCheckoutOrderWire(
    [property: JsonPropertyName("RefNo")] string? RefNo,
    [property: JsonPropertyName("ExternalReference")] string? ExternalReference,
    [property: JsonPropertyName("Status")] string? Status,
    [property: JsonPropertyName("MerchantCode")] string? MerchantCode,
    [property: JsonPropertyName("Currency")] string? Currency,
    [property: JsonPropertyName("NetDiscountedPrice")] decimal? NetDiscountedPrice,
    [property: JsonPropertyName("TestOrder")] bool? TestOrder)
{
    /// <summary>Converts the wire order into the plugin's own order.</summary>
    /// <returns>The order.</returns>
    public TwoCheckoutOrder ToDomain()
    {
        return new TwoCheckoutOrder(
            RefNo,
            ExternalReference,
            Status,
            MerchantCode,
            Currency,
            NetDiscountedPrice,
            TestOrder);
    }
}
