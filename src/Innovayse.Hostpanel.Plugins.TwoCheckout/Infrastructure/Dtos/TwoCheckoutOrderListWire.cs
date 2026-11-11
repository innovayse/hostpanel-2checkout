using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure.Dtos;

/// <summary>The answer of the orders search: one page of orders and the pagination.</summary>
/// <param name="Items">The orders of the page.</param>
/// <param name="Pagination">The pagination, which says how many orders match in all.</param>
internal sealed record TwoCheckoutOrderListWire(
    [property: JsonPropertyName("Items")] IReadOnlyList<TwoCheckoutOrderWire>? Items,
    [property: JsonPropertyName("Pagination")] TwoCheckoutPaginationWire? Pagination);
