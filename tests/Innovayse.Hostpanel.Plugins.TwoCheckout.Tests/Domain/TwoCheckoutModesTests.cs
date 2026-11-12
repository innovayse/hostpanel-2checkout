using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>What each mode means for the orders, and that a value that is no mode is never taken for one.</summary>
public sealed class TwoCheckoutModesTests
{
    /// <summary>Test mode places test orders and live mode places real ones.</summary>
    [Fact]
    public void IsTest_DefinedModes_AreTestOrLive()
    {
        Assert.True(TwoCheckoutModes.IsTest(TwoCheckoutMode.Test));
        Assert.False(TwoCheckoutModes.IsTest(TwoCheckoutMode.Live));
    }

    /// <summary>A value that is not a defined mode is refused, never read as live.</summary>
    [Fact]
    public void IsTest_UndefinedMode_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TwoCheckoutModes.IsTest((TwoCheckoutMode)99));
    }
}
