using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>What a hosted buy link asks 2Checkout to charge, before it is signed.</summary>
/// <param name="MerchantCode">The merchant code of the account; public, it is part of every buy link.</param>
/// <param name="Currency">The currency to charge in.</param>
/// <param name="AmountMinor">The amount in minor units; positive.</param>
/// <param name="ProductName">
/// The name of the one dynamic product the payer sees, free of the characters that split a product list.
/// </param>
/// <param name="ExternalReference">
/// The reference that ties the order back to the host's payment; the gateway order id.
/// </param>
/// <param name="ReturnUrl">The https address the payer is sent back to after the purchase.</param>
/// <param name="Mode">Whether the link asks for a test order or a real one.</param>
/// <param name="PayerEmail">
/// The payer's e-mail address, put in the link as a convenience when it is a plain address, or <see langword="null"/>.
/// It is personal data and is never logged.
/// </param>
/// <param name="Language">
/// The language the host asked for, put in the link when the checkout is known to offer it, or <see langword="null"/>.
/// </param>
/// <param name="PayerName">
/// The payer's full name or company name, put in the link when it is usable, or <see langword="null"/>. It is personal
/// data and is never logged.
/// </param>
/// <param name="PayerPhone">
/// The payer's phone number, put in the link when it is usable, or <see langword="null"/>. It is personal data and is
/// never logged.
/// </param>
/// <param name="BillingCountry">
/// The billing country as an ISO 3166-1 alpha-2 code, put in the link when it is one, or <see langword="null"/>.
/// </param>
internal sealed record TwoCheckoutBuyLink(
    string MerchantCode,
    TwoCheckoutCurrency Currency,
    long AmountMinor,
    string ProductName,
    string ExternalReference,
    string ReturnUrl,
    TwoCheckoutMode Mode,
    string? PayerEmail = null,
    string? Language = null,
    string? PayerName = null,
    string? PayerPhone = null,
    string? BillingCountry = null);
