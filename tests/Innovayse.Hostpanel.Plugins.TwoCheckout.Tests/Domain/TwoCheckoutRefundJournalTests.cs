using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>The record kept of every refund of the host: its key, its text and how it is read back.</summary>
public sealed class TwoCheckoutRefundJournalTests
{
    /// <summary>The key is the prefix and the SHA-256 of the refund id as hex, so any id gives a valid store key.</summary>
    [Fact]
    public void KeyFor_HashesTheRefundId()
    {
        var key = TwoCheckoutRefundJournal.KeyFor("refund-1");

        Assert.Matches("^refund:[0-9a-f]{64}$", key);
        Assert.Equal(key, TwoCheckoutRefundJournal.KeyFor("refund-1"));
    }

    /// <summary>Different refund ids never share a key, whatever characters they hold.</summary>
    [Fact]
    public void KeyFor_DifferentIds_GiveDifferentKeys()
    {
        var keys = new[] { "refund-1", "refund-2", "Refund-1", "refund 1", "рефанд;1" }.Select(TwoCheckoutRefundJournal.KeyFor).ToList();

        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.All(keys, key => Assert.Matches("^refund:[0-9a-f]{64}$", key));
    }

    /// <summary>A blank refund id is refused instead of getting a shared key.</summary>
    /// <param name="refundId">The refund id.</param>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void KeyFor_BlankId_Throws(string refundId)
    {
        Assert.Throws<ArgumentException>(() => TwoCheckoutRefundJournal.KeyFor(refundId));
    }

    /// <summary>The reference of a refund is the order number and the refund id, so a repeat answers the same reference.</summary>
    [Fact]
    public void ReferenceFor_JoinsTheOrderAndTheRefundId()
    {
        Assert.Equal("999001-refund-1", TwoCheckoutRefundJournal.ReferenceFor("999001", "refund-1"));
    }

    /// <summary>A started record reads back as started with its amount and no reference.</summary>
    [Fact]
    public void Read_StartedRecord_RoundTrips()
    {
        var entry = TwoCheckoutRefundJournal.Read(TwoCheckoutRefundJournal.Started(525));

        Assert.Equal(new TwoCheckoutRefundEntry(TwoCheckoutRefundProgress.Started, 525, null), entry);
    }

    /// <summary>A done record reads back as done with its amount and reference, even when the reference holds the separator.</summary>
    [Fact]
    public void Read_DoneRecord_RoundTrips()
    {
        var entry = TwoCheckoutRefundJournal.Read(TwoCheckoutRefundJournal.Done(525, "999001-a;b"));

        Assert.Equal(new TwoCheckoutRefundEntry(TwoCheckoutRefundProgress.Done, 525, "999001-a;b"), entry);
    }

    /// <summary>Nothing stored reads as no record.</summary>
    [Fact]
    public void Read_NothingStored_IsNull()
    {
        Assert.Null(TwoCheckoutRefundJournal.Read(null));
    }

    /// <summary>Anything stored that the plugin did not write is raised instead of being taken for a new refund.</summary>
    /// <param name="stored">The stored text.</param>
    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("started")]
    [InlineData("started;abc")]
    [InlineData("started;-5")]
    [InlineData("started;5;extra")]
    [InlineData("done;5")]
    [InlineData("done;5;")]
    [InlineData("done;x;ref")]
    [InlineData("finished;5;ref")]
    public void Read_UnknownText_Throws(string stored)
    {
        Assert.Throws<InvalidOperationException>(() => TwoCheckoutRefundJournal.Read(stored));
    }

    /// <summary>A done record needs a reference.</summary>
    [Fact]
    public void Done_BlankReference_Throws()
    {
        Assert.Throws<ArgumentException>(() => TwoCheckoutRefundJournal.Done(5, " "));
    }

    /// <summary>A new refund id is 32 hex digits and never repeats.</summary>
    [Fact]
    public void NewRefundId_IsRandom()
    {
        var first = TwoCheckoutRefundJournal.NewRefundId();

        Assert.Matches("^[0-9a-f]{32}$", first);
        Assert.NotEqual(first, TwoCheckoutRefundJournal.NewRefundId());
    }
}
