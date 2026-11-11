using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure.Dtos;

/// <summary>The <c>Pagination</c> object of a list answer.</summary>
/// <param name="Count">The total number of orders that match the search, across all pages.</param>
internal sealed record TwoCheckoutPaginationWire(
    [property: JsonPropertyName("Count")] int? Count);
