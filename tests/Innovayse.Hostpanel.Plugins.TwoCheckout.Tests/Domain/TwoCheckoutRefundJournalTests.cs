using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>
/// The record kept of every refund of the host: its key, its text, how it is read back, and which attempts an
/// administrator released.
/// </summary>
public sealed class TwoCheckoutRefundJournalTests
{
    /// <summary>
    /// The key is the prefix and the SHA-256 of the refund id as hex, so any id gives a valid store key.
    /// </summary>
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
        var ids = new[] { "refund-1", "refund-2", "Refund-1", "refund 1", "рефанд;1" };

        var keys = ids.Select(TwoCheckoutRefundJournal.KeyFor).ToList();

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

    /// <summary>
    /// The reference of a refund is the order number and the refund id, so a repeat answers the same one.
    /// </summary>
    [Fact]
    public void ReferenceFor_JoinsTheOrderAndTheRefundId()
    {
        Assert.Equal("999001-refund-1", TwoCheckoutRefundJournal.ReferenceFor("999001", "refund-1"));
    }

    /// <summary>A started record reads back as started with its amount, its attempt and no reference.</summary>
    [Fact]
    public void Read_StartedRecord_RoundTrips()
    {
        var entry = TwoCheckoutRefundJournal.Read(TwoCheckoutRefundJournal.Started(525, 2));

        Assert.Equal(new TwoCheckoutRefundEntry(TwoCheckoutRefundProgress.Started, 525, 2, null), entry);
    }

    /// <summary>A refused record reads back as refused with its amount, its attempt and no reference.</summary>
    [Fact]
    public void Read_RefusedRecord_RoundTrips()
    {
        var entry = TwoCheckoutRefundJournal.Read(TwoCheckoutRefundJournal.Refused(525, 3));

        Assert.Equal(new TwoCheckoutRefundEntry(TwoCheckoutRefundProgress.Refused, 525, 3, null), entry);
    }

    /// <summary>
    /// A done record reads back as done with its amount, attempt and reference, even when the reference holds the
    /// separator.
    /// </summary>
    [Fact]
    public void Read_DoneRecord_RoundTrips()
    {
        var entry = TwoCheckoutRefundJournal.Read(TwoCheckoutRefundJournal.Done(525, 2, "999001-a;b"));

        Assert.Equal(new TwoCheckoutRefundEntry(TwoCheckoutRefundProgress.Done, 525, 2, "999001-a;b"), entry);
    }

    /// <summary>The records are written as the word, the amount and the attempt, and the reference for done.</summary>
    [Fact]
    public void Records_AreWrittenAsTheirParts()
    {
        Assert.Equal("started;525;2", TwoCheckoutRefundJournal.Started(525, 2));
        Assert.Equal("refused;525;2", TwoCheckoutRefundJournal.Refused(525, 2));
        Assert.Equal("done;525;2;999001-refund-1", TwoCheckoutRefundJournal.Done(525, 2, "999001-refund-1"));
    }

    /// <summary>Nothing stored reads as no record.</summary>
    [Fact]
    public void Read_NothingStored_IsNull()
    {
        Assert.Null(TwoCheckoutRefundJournal.Read(null));
    }

    /// <summary>
    /// Anything stored that the plugin did not write is raised instead of being taken for a new refund.
    /// </summary>
    /// <param name="stored">The stored text.</param>
    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("started")]
    [InlineData("started;525")]
    [InlineData("started;abc;1")]
    [InlineData("started;-5;1")]
    [InlineData("started;5;0")]
    [InlineData("started;5;-1")]
    [InlineData("started;5;x")]
    [InlineData("started;5;1;extra")]
    [InlineData("refused;5")]
    [InlineData("refused;5;1;extra")]
    [InlineData("done;5;1")]
    [InlineData("done;5;1;")]
    [InlineData("done;x;1;ref")]
    [InlineData("done;5;0;ref")]
    [InlineData("finished;5;1;ref")]
    public void Read_UnknownText_Throws(string stored)
    {
        Assert.Throws<InvalidOperationException>(() => TwoCheckoutRefundJournal.Read(stored));
    }

    /// <summary>A done record needs a reference.</summary>
    [Fact]
    public void Done_BlankReference_Throws()
    {
        Assert.Throws<ArgumentException>(() => TwoCheckoutRefundJournal.Done(5, 1, " "));
    }

    /// <summary>A new refund id is 32 hex digits and never repeats.</summary>
    [Fact]
    public void NewRefundId_IsRandom()
    {
        var first = TwoCheckoutRefundJournal.NewRefundId();

        Assert.Matches("^[0-9a-f]{32}$", first);
        Assert.NotEqual(first, TwoCheckoutRefundJournal.NewRefundId());
    }

    /// <summary>The entry that releases an attempt is the refund id, an at sign and the attempt number.</summary>
    [Fact]
    public void ReleaseEntryFor_JoinsTheRefundIdAndTheAttempt()
    {
        Assert.Equal("refund-1@2", TwoCheckoutRefundJournal.ReleaseEntryFor("refund-1", 2));
    }

    /// <summary>A blank refund id has no release entry.</summary>
    [Fact]
    public void ReleaseEntryFor_BlankId_Throws()
    {
        Assert.Throws<ArgumentException>(() => TwoCheckoutRefundJournal.ReleaseEntryFor(" ", 1));
    }

    /// <summary>An attempt is released when the list holds its entry, whatever separates the entries.</summary>
    /// <param name="releasedEntries">The text of the setting.</param>
    [Theory]
    [InlineData("refund-1@2")]
    [InlineData("refund-0@1\nrefund-1@2\nrefund-2@1")]
    [InlineData("refund-0@1, refund-1@2;refund-2@1")]
    [InlineData("  refund-1@2\r\n")]
    public void IsReleased_EntryInTheList_IsTrue(string releasedEntries)
    {
        Assert.True(TwoCheckoutRefundJournal.IsReleased(releasedEntries, "refund-1", 2));
    }

    /// <summary>
    /// An entry that is not in the list, a list that is empty or missing, an entry of another attempt, and an entry
    /// that only contains a listed one are not released.
    /// </summary>
    /// <param name="releasedEntries">The text of the setting.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("refund-1")]
    [InlineData("refund-1@1")]
    [InlineData("refund-1@3")]
    [InlineData("refund-1@20")]
    [InlineData("refund-10@2")]
    [InlineData("REFUND-1@2")]
    [InlineData("refund-1@2x")]
    public void IsReleased_EntryNotInTheList_IsFalse(string? releasedEntries)
    {
        Assert.False(TwoCheckoutRefundJournal.IsReleased(releasedEntries, "refund-1", 2));
    }
}
