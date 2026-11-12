using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>The product name the payer sees on the hosted checkout.</summary>
public sealed class TwoCheckoutProductNamesTests
{
    /// <summary>A description is used as the name.</summary>
    [Fact]
    public void For_Description_IsUsed()
    {
        Assert.Equal("Hosting plan, one month", TwoCheckoutProductNames.For("Hosting plan, one month", "INV-1"));
    }

    /// <summary>With no description the name is the invoice number.</summary>
    /// <param name="description">The description as given.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void For_NoDescription_NamesTheInvoice(string? description)
    {
        Assert.Equal("Invoice INV-1", TwoCheckoutProductNames.For(description, "INV-1"));
    }

    /// <summary>The character that separates products, and control characters, never reach the name.</summary>
    [Fact]
    public void For_SeparatorAndControlCharacters_AreReplaced()
    {
        Assert.Equal("one  two three", TwoCheckoutProductNames.For("one;\ntwo\tthree", "INV-1"));
        Assert.DoesNotContain(';', TwoCheckoutProductNames.For("a;b;c", "INV-1"));
    }

    /// <summary>A description that is only separators falls back to the invoice name instead of being empty.</summary>
    [Fact]
    public void For_OnlySeparators_NamesTheInvoice()
    {
        Assert.Equal("Invoice INV-1", TwoCheckoutProductNames.For(";;;", "INV-1"));
    }

    /// <summary>A long description is cut to the limit.</summary>
    [Fact]
    public void For_LongDescription_IsCut()
    {
        var name = TwoCheckoutProductNames.For(new string('x', 500), "INV-1");

        Assert.Equal(TwoCheckoutProductNames.MaxLength, name.Length);
    }

    /// <summary>The cut never splits a surrogate pair, which would leave an invalid character in the link.</summary>
    [Fact]
    public void For_CutInsideAPair_DropsTheHalfPair()
    {
        var description = new string('x', TwoCheckoutProductNames.MaxLength - 1) + "\U0001F600";

        var name = TwoCheckoutProductNames.For(description, "INV-1");

        Assert.Equal(new string('x', TwoCheckoutProductNames.MaxLength - 1), name);
    }
}
