using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure.Dtos;

/// <summary>The body of a failed call. Only the code is read; the free-text message is never kept.</summary>
/// <param name="ErrorCode">2Checkout's machine-readable error code, for example <c>INVALID_CUSTOMER</c>.</param>
internal sealed record TwoCheckoutErrorWire(
    [property: JsonPropertyName("error_code")] string? ErrorCode);
