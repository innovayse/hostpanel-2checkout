namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

/// <summary>
/// Whether the plugin places and reads test orders or real ones. 2Checkout has one account and one set of credentials for
/// both, so the mode is the only thing that separates them. Values start at 1.
/// </summary>
internal enum TwoCheckoutMode
{
    /// <summary>Test orders: the buy link asks for a test order and only test orders are read.</summary>
    Test = 1,

    /// <summary>Real orders: the buy link asks for a real order and test orders are never read.</summary>
    Live = 2,
}
