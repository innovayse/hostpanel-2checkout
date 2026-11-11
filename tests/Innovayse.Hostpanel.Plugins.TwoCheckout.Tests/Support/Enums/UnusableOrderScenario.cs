namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support.Enums;

/// <summary>
/// What is wrong with a complete order that must not be trusted as a payment. Public, because a theory takes
/// it as an argument.
/// </summary>
public enum UnusableOrderScenario
{
    /// <summary>The order belongs to another merchant account.</summary>
    OtherMerchant = 1,

    /// <summary>The order does not state its merchant account.</summary>
    NoMerchant = 2,

    /// <summary>The order carries another external reference.</summary>
    OtherReference = 3,

    /// <summary>The order carries no external reference.</summary>
    NoReference = 4,

    /// <summary>The order has no reference number.</summary>
    NoOrderNumber = 5,

    /// <summary>The order does not say whether it is a test order.</summary>
    NoTestFlag = 6,

    /// <summary>The order was paid in another known currency.</summary>
    OtherCurrency = 7,

    /// <summary>The order was paid in a currency the plugin does not know.</summary>
    UnknownCurrency = 8,

    /// <summary>The order states no currency.</summary>
    NoCurrency = 9,

    /// <summary>The order states no price.</summary>
    NoPrice = 10,

    /// <summary>The order price is zero.</summary>
    ZeroPrice = 11,

    /// <summary>The order price is negative.</summary>
    NegativePrice = 12,

    /// <summary>The order price has more decimal places than the currency, so it would need rounding.</summary>
    PriceNeedingRounding = 13,

    /// <summary>The order price is too large for a minor unit.</summary>
    PriceTooLarge = 14,
}
