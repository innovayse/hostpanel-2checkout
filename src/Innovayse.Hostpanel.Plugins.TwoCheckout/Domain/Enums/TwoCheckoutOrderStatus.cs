namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

/// <summary>
/// The status of a 2Checkout order (<c>PENDING</c>, <c>AUTHRECEIVED</c>, <c>COMPLETE</c>, <c>CANCELED</c>,
/// <c>REVERSED</c>, <c>REFUND</c>). Read with <see cref="TwoCheckoutWire.Parse{TEnum}"/>. Values start at 1.
/// </summary>
internal enum TwoCheckoutOrderStatus
{
    /// <summary>A status this plugin does not know; treated as not finished.</summary>
    Unknown = 1,

    /// <summary>2Checkout has not blocked the amount yet, or the payer chose an offline payment method.</summary>
    Pending = 2,

    /// <summary>2Checkout blocked the amount but has not finished collecting the funds.</summary>
    AuthReceived = 3,

    /// <summary>The payer completed the purchase.</summary>
    Complete = 4,

    /// <summary>2Checkout canceled the order, for example because the funds did not arrive in time.</summary>
    Canceled = 5,

    /// <summary>2Checkout reversed an order that never reached the complete stage.</summary>
    Reversed = 6,

    /// <summary>The order was completed and then refunded.</summary>
    Refund = 7,
}
