using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure.Dtos;

/// <summary>The <c>Pagination</c> object of a list answer.</summary>
/// <param name="Count">
/// The total number of orders that match the search, across all pages. An assumption about 2Checkout (see the README,
/// "Assumptions to verify in the test account").
/// </param>
internal sealed record TwoCheckoutPaginationWire([property: JsonPropertyName("Count")] int? Count);
