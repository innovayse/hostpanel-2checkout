using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>Reading 2Checkout's status words into the plugin's enum.</summary>
public sealed class TwoCheckoutWireTests
{
    /// <summary>Every documented status word reads as its member, whatever its case.</summary>
    /// <param name="word">The word as 2Checkout wrote it.</param>
    /// <param name="expected">The name of the expected member.</param>
    [Theory]
    [InlineData("COMPLETE", nameof(TwoCheckoutOrderStatus.Complete))]
    [InlineData("complete", nameof(TwoCheckoutOrderStatus.Complete))]
    [InlineData("PENDING", nameof(TwoCheckoutOrderStatus.Pending))]
    [InlineData("AUTHRECEIVED", nameof(TwoCheckoutOrderStatus.AuthReceived))]
    [InlineData("AUTH_RECEIVED", nameof(TwoCheckoutOrderStatus.AuthReceived))]
    [InlineData("CANCELED", nameof(TwoCheckoutOrderStatus.Canceled))]
    [InlineData("REVERSED", nameof(TwoCheckoutOrderStatus.Reversed))]
    [InlineData("REFUND", nameof(TwoCheckoutOrderStatus.Refund))]
    public void Parse_DocumentedWord_ReadsAsItsMember(string word, string expected)
    {
        var status = TwoCheckoutWire.Parse(word, TwoCheckoutOrderStatus.Unknown);

        Assert.Equal(Enum.Parse<TwoCheckoutOrderStatus>(expected), status);
    }

    /// <summary>
    /// A word that is missing, empty, numeric or not a member reads as the unknown member, never as a success.
    /// </summary>
    /// <param name="word">The word as 2Checkout wrote it.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("_")]
    [InlineData("5")]
    [InlineData("4")]
    [InlineData("PAID")]
    [InlineData("COMPLETE,PENDING")]
    public void Parse_AnythingElse_ReadsAsUnknown(string? word)
    {
        var status = TwoCheckoutWire.Parse(word, TwoCheckoutOrderStatus.Unknown);

        Assert.Equal(TwoCheckoutOrderStatus.Unknown, status);
    }
}
