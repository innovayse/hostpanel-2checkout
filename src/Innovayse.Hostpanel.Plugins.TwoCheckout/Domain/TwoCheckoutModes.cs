using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// What each <see cref="TwoCheckoutMode"/> means for the orders. This is the one place that turns a mode into the test
/// flag, so a value that is not a defined mode is refused instead of being taken for real money.
/// </summary>
internal static class TwoCheckoutModes
{
    /// <summary>Tells whether a mode places and reads test orders.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns><see langword="true"/> for test orders, <see langword="false"/> for real ones.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public static bool IsTest(TwoCheckoutMode mode)
    {
        return mode switch
        {
            TwoCheckoutMode.Test => true,
            TwoCheckoutMode.Live => false,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Not a defined mode."),
        };
    }
}
