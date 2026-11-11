namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

/// <summary>
/// How far a refund of the host got, as the plugin recorded it before and after it called 2Checkout. Values start at 1.
/// </summary>
internal enum TwoCheckoutRefundProgress
{
    /// <summary>
    /// The plugin was about to call 2Checkout; whether the call was made, and whether it worked, is not known.
    /// </summary>
    Started = 1,

    /// <summary>2Checkout registered the refund.</summary>
    Done = 2,
}
