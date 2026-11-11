using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// The record the plugin keeps of every refund it makes under a refund id of the host. 2Checkout has no idempotency
/// key for a refund and its order does not report how much was refunded, so a retry cannot be told from a new refund
/// by asking 2Checkout. The plugin writes <see cref="TwoCheckoutRefundProgress.Started"/> before it calls 2Checkout and
/// <see cref="TwoCheckoutRefundProgress.Done"/> after, and a retry reads the record first. This type writes and reads
/// the text that is stored, and reads the list of refund ids an administrator released; the store itself belongs to
/// the host.
/// </summary>
internal static class TwoCheckoutRefundJournal
{
    /// <summary>
    /// The start of every key, so the plugin's refund records are told apart from anything else it keeps.
    /// </summary>
    private const string KeyPrefix = "refund:";

    /// <summary>The character that separates the parts of a stored record.</summary>
    private const char Separator = ';';

    /// <summary>The word that marks a refund as started.</summary>
    private const string StartedWord = "started";

    /// <summary>The word that marks a refund as done.</summary>
    private const string DoneWord = "done";

    /// <summary>The number of parts of a started record: the word and the amount.</summary>
    private const int StartedParts = 2;

    /// <summary>The number of parts of a done record: the word, the amount and the reference.</summary>
    private const int DoneParts = 3;

    /// <summary>The format that writes a GUID as 32 digits with no separators.</summary>
    private const string GuidFormat = "N";

    /// <summary>The characters that separate the refund ids in the list of released refunds.</summary>
    private static readonly char[] ReleaseSeparators = [',', ';', ' ', '\t', '\r', '\n'];

    /// <summary>
    /// Makes the id of a refund the host gave no id for, so it is recorded like any other and never matches
    /// an earlier one.
    /// </summary>
    /// <returns>A new random id of 32 hex digits.</returns>
    public static string NewRefundId()
    {
        return Guid.NewGuid().ToString(GuidFormat);
    }

    /// <summary>
    /// Gets the store key of a refund. The refund id is hashed, so a key is always a valid store key
    /// whatever the id holds.
    /// </summary>
    /// <param name="refundId">The host's stable refund id.</param>
    /// <returns>The key, <c>refund:</c> followed by the SHA-256 of the id as lower-case hex.</returns>
    public static string KeyFor(string refundId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refundId);

        return KeyPrefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refundId))).ToLowerInvariant();
    }

    /// <summary>
    /// Gets the gateway reference of a refund: the reference number of the order and the host's refund id.
    /// </summary>
    /// <param name="refNo">The 2Checkout reference number of the refunded order.</param>
    /// <param name="refundId">The host's stable refund id.</param>
    /// <returns>The reference, the same for every repeat of the refund.</returns>
    public static string ReferenceFor(string refNo, string refundId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refNo);
        ArgumentException.ThrowIfNullOrWhiteSpace(refundId);

        return refNo + "-" + refundId;
    }

    /// <summary>Writes the record of a refund that is about to be sent.</summary>
    /// <param name="amountMinor">The amount of the refund, in minor units.</param>
    /// <returns>The text to store.</returns>
    public static string Started(long amountMinor)
    {
        return string.Join(Separator, StartedWord, amountMinor.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Writes the record of a refund that 2Checkout registered.</summary>
    /// <param name="amountMinor">The amount of the refund, in minor units.</param>
    /// <param name="reference">The gateway reference of the refund.</param>
    /// <returns>The text to store.</returns>
    public static string Done(long amountMinor, string reference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);

        return string.Join(Separator, DoneWord, amountMinor.ToString(CultureInfo.InvariantCulture), reference);
    }

    /// <summary>Reads a stored record.</summary>
    /// <param name="stored">The stored text; <see langword="null"/> when nothing is stored under the key.</param>
    /// <returns>The record, or <see langword="null"/> when nothing is stored.</returns>
    /// <exception cref="InvalidOperationException">
    /// Something is stored that this plugin did not write, so the refund cannot be told from a new one.
    /// </exception>
    public static TwoCheckoutRefundEntry? Read(string? stored)
    {
        if (stored is null)
        {
            return null;
        }

        var parts = stored.Split(Separator, DoneParts);
        if (parts.Length == StartedParts
            && parts[0] == StartedWord
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var startedAmount))
        {
            return new TwoCheckoutRefundEntry(TwoCheckoutRefundProgress.Started, startedAmount, null);
        }

        if (parts.Length == DoneParts
            && parts[0] == DoneWord
            && parts[2].Length > 0
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var doneAmount))
        {
            return new TwoCheckoutRefundEntry(TwoCheckoutRefundProgress.Done, doneAmount, parts[2]);
        }

        throw new InvalidOperationException(
            "2Checkout: the record kept for this refund is not one this plugin wrote, "
            + "so a repeat cannot be told from a new refund.");
    }

    /// <summary>
    /// Tells whether an administrator released a refund id: checked in 2Checkout and found not refunded there.
    /// </summary>
    /// <param name="releasedIds">
    /// The text of the <c>refund_release_ids</c> setting: refund ids separated by commas, semicolons or white space;
    /// may be <see langword="null"/>.
    /// </param>
    /// <param name="refundId">The host's stable refund id.</param>
    /// <returns><see langword="true"/> when the id is in the list, compared exactly.</returns>
    public static bool IsReleased(string? releasedIds, string refundId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refundId);

        return releasedIds is not null
            && releasedIds.Split(ReleaseSeparators, StringSplitOptions.RemoveEmptyEntries)
                .Contains(refundId, StringComparer.Ordinal);
    }
}
