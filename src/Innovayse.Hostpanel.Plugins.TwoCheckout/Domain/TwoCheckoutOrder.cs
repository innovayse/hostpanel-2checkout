namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>An order as the plugin understands it, free of any wire format.</summary>
/// <param name="RefNo">
/// The 2Checkout reference number of the order, the transaction id of a paid payment and what a refund
/// is made against.
/// </param>
/// <param name="ExternalReference">
/// The external reference the buy link set; the gateway order id of the payment.
/// </param>
/// <param name="Status">The status word exactly as 2Checkout wrote it, for example <c>COMPLETE</c>.</param>
/// <param name="MerchantCode">The merchant account the order belongs to.</param>
/// <param name="Currency">
/// The alphabetic ISO 4217 currency code the payer paid in, in whatever case 2Checkout wrote it.
/// </param>
/// <param name="NetDiscountedPrice">
/// The order value excluding tax and after discounts, in whole units of <paramref name="Currency"/>, when
/// 2Checkout stated it.
/// </param>
/// <param name="TestOrder">
/// Whether 2Checkout says the order is a test order, or <see langword="null"/> when it does not say.
/// </param>
internal sealed record TwoCheckoutOrder(
    string? RefNo,
    string? ExternalReference,
    string? Status,
    string? MerchantCode,
    string? Currency,
    decimal? NetDiscountedPrice,
    bool? TestOrder);
