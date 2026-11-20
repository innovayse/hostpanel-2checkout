using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Infrastructure;

/// <summary>The paths and queries the plugin calls: what they carry and that nothing can change their shape.</summary>
public sealed class TwoCheckoutEndpointsTests
{
    /// <summary>The search asks for one reference and one mode, from the start date, with the page limit.</summary>
    [Fact]
    public void OrderSearch_CarriesTheReferenceTheModeAndTheStartDate()
    {
        var now = new DateTimeOffset(2026, 11, 12, 10, 20, 30, TimeSpan.Zero);

        var path = TwoCheckoutEndpoints.OrderSearch("hostpanel-INV-1", TwoCheckoutMode.Live, now);

        Assert.Equal(
            "/orders/?ExternalRefNo=hostpanel-INV-1&IncludeTestOrders=NO&StartDate=2026-08-14&Limit=100", path);
    }

    /// <summary>A mode that is not defined is refused.</summary>
    [Fact]
    public void OrderSearch_UndefinedMode_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => TwoCheckoutEndpoints.OrderSearch("hostpanel-INV-1", (TwoCheckoutMode)99, DateTimeOffset.UtcNow));
    }

    /// <summary>The path of one order holds the reference number, escaped so it cannot change the path.</summary>
    [Fact]
    public void Order_EscapesTheReferenceNumber()
    {
        Assert.Equal("/orders/999001/", TwoCheckoutEndpoints.Order("999001"));
        Assert.Equal("/orders/..%2Frefund/", TwoCheckoutEndpoints.Order("../refund"));
    }

    /// <summary>The path of a refund holds the reference number, escaped so it cannot change the path.</summary>
    [Fact]
    public void Refund_EscapesTheReferenceNumber()
    {
        Assert.Equal("/orders/999001/refund/", TwoCheckoutEndpoints.Refund("999001"));
        Assert.Equal("/orders/1%2F2/refund/", TwoCheckoutEndpoints.Refund("1/2"));
    }

    /// <summary>The credentials probe asks for the first order of the account only.</summary>
    [Fact]
    public void CredentialsProbe_AsksForOneOrder()
    {
        Assert.Equal("/orders/?Limit=1", TwoCheckoutEndpoints.CredentialsProbe);
    }
}
