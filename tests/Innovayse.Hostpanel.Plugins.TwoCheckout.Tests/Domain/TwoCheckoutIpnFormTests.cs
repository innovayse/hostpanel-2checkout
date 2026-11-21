using System.Text;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>Reading the form body of a notification: order, repeated names, empty values and encoding.</summary>
public sealed class TwoCheckoutIpnFormTests
{
    /// <summary>Reads a body text as the host hands it over, in UTF-8.</summary>
    /// <param name="body">The form encoded body.</param>
    /// <returns>The form.</returns>
    private static TwoCheckoutIpnForm Parse(string body)
    {
        return TwoCheckoutIpnForm.Parse(Encoding.UTF8.GetBytes(body));
    }

    /// <summary>The fields keep the order they were sent in and a repeated name is kept every time.</summary>
    [Fact]
    public void Parse_RepeatedNames_KeepsEveryFieldInOrder()
    {
        var form = Parse("A=1&IPN_PID%5B%5D=7&B=2&IPN_PID%5B%5D=8");

        Assert.Equal(new[] { "A", "IPN_PID[]", "B", "IPN_PID[]" }, form.Fields.Select(f => f.Key).ToArray());
        Assert.Equal(new[] { "1", "7", "2", "8" }, form.Fields.Select(f => f.Value).ToArray());
    }

    /// <summary>The first value of a repeated name is the one read.</summary>
    [Fact]
    public void First_RepeatedName_GivesTheFirstValue()
    {
        var form = Parse("IPN_PID%5B%5D=7&IPN_PID%5B%5D=8");

        Assert.Equal("7", form.First("IPN_PID[]"));
    }

    /// <summary>A name that was not sent has no value, and the case of a name matters.</summary>
    [Fact]
    public void First_NameNotSent_IsNull()
    {
        var form = Parse("REFNO=1");

        Assert.Null(form.First("REFNOEXT"));
        Assert.Null(form.First("refno"));
    }

    /// <summary>A plus is a space, an escape is decoded and an empty value stays an empty text.</summary>
    [Fact]
    public void Parse_EncodedAndEmptyValues_AreDecoded()
    {
        var form = Parse("NAME=Jo+%C3%A9&EMPTY=&BARE");

        Assert.Equal("Jo é", form.First("NAME"));
        Assert.Equal(string.Empty, form.First("EMPTY"));
        Assert.Equal(string.Empty, form.First("BARE"));
    }

    /// <summary>An empty body and a pair without a name give no field.</summary>
    [Fact]
    public void Parse_EmptyBodyAndNamelessPair_GiveNoField()
    {
        Assert.Empty(Parse(string.Empty).Fields);
        Assert.Empty(Parse("=1").Fields);
    }
}
