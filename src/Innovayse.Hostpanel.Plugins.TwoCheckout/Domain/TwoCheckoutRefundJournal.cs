using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// The record the plugin keeps of every refund it makes under a refund id of the host. 2Checkout has no idempotency
/// key for a refund and its order does not report how much was refunded, so a retry cannot be told from a new refund
/// by asking 2Checkout. The plugin writes <see cref="TwoCheckoutRefundProgress.Started"/> before it calls 2Checkout and
/// <see cref="TwoCheckoutRefundProgress.Done"/> after, and a retry reads the record first. Every record carries the
/// number of the attempt it belongs to, which only grows for a refund id; an administrator releases one attempt by
/// naming it, so a release can never apply to a later attempt. This type writes and reads the text that is stored, and
/// reads the list of attempts an administrator released; the store itself belongs to the host.
/// </summary>
internal static class TwoCheckoutRefundJournal
{
    /// <summary>The number of the first attempt of a refund id.</summary>
    public const int FirstAttempt = 1;

    /// <summary>
    /// The start of every key, so the plugin's refund records are told apart from anything else it keeps.
    /// </summary>
    private const string KeyPrefix = "refund:";

    /// <summary>The character that separates the parts of a stored record.</summary>
    private const char Separator = ';';

    /// <summary>The character between a refund id and an attempt number in a released entry.</summary>
    private const char AttemptMark = '@';

    /// <summary>The word that marks a refund as started.</summary>
    private const string StartedWord = "started";

    /// <summary>The word that marks a refund as refused by 2Checkout, which proved it did nothing.</summary>
    private const string RefusedWord = "refused";

    /// <summary>The word that marks a refund as done.</summary>
    private const string DoneWord = "done";

    /// <summary>The number of parts of a started or refused record: the word, the amount and the attempt.</summary>
    private const int AttemptParts = 3;

    /// <summary>
    /// The number of parts of a done record: the word, the amount, the attempt and the reference.
    /// </summary>
    private const int DoneParts = 4;

    /// <summary>The format that writes a GUID as 32 digits with no separators.</summary>
    private const string GuidFormat = "N";

    /// <summary>The characters that separate the entries in the list of released attempts.</summary>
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
    /// <exception cref="ArgumentException"><paramref name="refundId"/> is null, empty or white space.</exception>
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
    /// <exception cref="ArgumentException">
    /// <paramref name="refNo"/> or <paramref name="refundId"/> is null, empty or white space.
    /// </exception>
    public static string ReferenceFor(string refNo, string refundId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refNo);
        ArgumentException.ThrowIfNullOrWhiteSpace(refundId);

        return refNo + "-" + refundId;
    }

    /// <summary>Writes the record of a refund attempt that is about to be sent.</summary>
    /// <param name="amountMinor">The amount of the refund, in minor units.</param>
    /// <param name="attempt">The number of the attempt, from <see cref="FirstAttempt"/>.</param>
    /// <returns>The text to store.</returns>
    public static string Started(long amountMinor, int attempt)
    {
        return Write(StartedWord, amountMinor, attempt);
    }

    /// <summary>
    /// Writes the record of a refund attempt that 2Checkout refused, which proved it did nothing, so the next attempt
    /// may be sent.
    /// </summary>
    /// <param name="amountMinor">The amount of the refund, in minor units.</param>
    /// <param name="attempt">The number of the attempt that was refused.</param>
    /// <returns>The text to store.</returns>
    public static string Refused(long amountMinor, int attempt)
    {
        return Write(RefusedWord, amountMinor, attempt);
    }

    /// <summary>Writes the record of a refund that 2Checkout registered.</summary>
    /// <param name="amountMinor">The amount of the refund, in minor units.</param>
    /// <param name="attempt">The number of the attempt that 2Checkout registered.</param>
    /// <param name="reference">The gateway reference of the refund.</param>
    /// <returns>The text to store.</returns>
    /// <exception cref="ArgumentException"><paramref name="reference"/> is null, empty or white space.</exception>
    public static string Done(long amountMinor, int attempt, string reference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);

        return Write(DoneWord, amountMinor, attempt) + Separator + reference;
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
        if (parts.Length >= AttemptParts && TryReadNumbers(parts[1], parts[2], out var amount, out var attempt))
        {
            if (parts.Length == AttemptParts && parts[0] == StartedWord)
            {
                return new TwoCheckoutRefundEntry(TwoCheckoutRefundProgress.Started, amount, attempt, null);
            }

            if (parts.Length == AttemptParts && parts[0] == RefusedWord)
            {
                return new TwoCheckoutRefundEntry(TwoCheckoutRefundProgress.Refused, amount, attempt, null);
            }

            if (parts.Length == DoneParts && parts[0] == DoneWord && parts[3].Length > 0)
            {
                return new TwoCheckoutRefundEntry(TwoCheckoutRefundProgress.Done, amount, attempt, parts[3]);
            }
        }

        throw new InvalidOperationException(
            "2Checkout: the record kept for this refund is not one this plugin wrote, "
            + "so a repeat cannot be told from a new refund.");
    }

    /// <summary>
    /// Gets the entry an administrator adds to the list of released attempts to release one attempt of a refund.
    /// </summary>
    /// <param name="refundId">
    /// The host's stable refund id. An id that holds a comma, a semicolon or white space cannot be listed, because
    /// those separate the entries, so an attempt of such a refund cannot be released.
    /// </param>
    /// <param name="attempt">The number of the attempt to release.</param>
    /// <returns>The entry, the refund id, <c>@</c> and the attempt number.</returns>
    /// <exception cref="ArgumentException"><paramref name="refundId"/> is null, empty or white space.</exception>
    public static string ReleaseEntryFor(string refundId, int attempt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refundId);

        return refundId + AttemptMark + attempt.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Tells whether an administrator released one attempt of a refund: checked in 2Checkout and found not refunded
    /// there.
    /// </summary>
    /// <param name="releasedEntries">
    /// The text of the <c>refund_release_ids</c> setting: entries from <see cref="ReleaseEntryFor"/> separated by
    /// commas, semicolons or white space; may be <see langword="null"/>.
    /// </param>
    /// <param name="refundId">The host's stable refund id.</param>
    /// <param name="attempt">The number of the attempt that is unclear.</param>
    /// <returns><see langword="true"/> when the entry of that attempt is in the list, compared exactly.</returns>
    /// <exception cref="ArgumentException"><paramref name="refundId"/> is null, empty or white space.</exception>
    public static bool IsReleased(string? releasedEntries, string refundId, int attempt)
    {
        var entry = ReleaseEntryFor(refundId, attempt);

        return releasedEntries is not null
            && releasedEntries.Split(ReleaseSeparators, StringSplitOptions.RemoveEmptyEntries)
                .Contains(entry, StringComparer.Ordinal);
    }

    /// <summary>Writes the part of a record every state shares: the word, the amount and the attempt.</summary>
    /// <param name="word">The word that names the state.</param>
    /// <param name="amountMinor">The amount of the refund, in minor units.</param>
    /// <param name="attempt">The number of the attempt.</param>
    /// <returns>The text.</returns>
    private static string Write(string word, long amountMinor, int attempt)
    {
        return string.Join(
            Separator,
            word,
            amountMinor.ToString(CultureInfo.InvariantCulture),
            attempt.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Reads the amount and the attempt of a stored record.</summary>
    /// <param name="amountText">The stored amount.</param>
    /// <param name="attemptText">The stored attempt number.</param>
    /// <param name="amount">The amount, when both are numbers.</param>
    /// <param name="attempt">The attempt number, when both are numbers and the attempt is at least the first.</param>
    /// <returns><see langword="true"/> when both were read.</returns>
    private static bool TryReadNumbers(string amountText, string attemptText, out long amount, out int attempt)
    {
        attempt = 0;
        return long.TryParse(amountText, NumberStyles.None, CultureInfo.InvariantCulture, out amount)
            && int.TryParse(attemptText, NumberStyles.None, CultureInfo.InvariantCulture, out attempt)
            && attempt >= FirstAttempt;
    }
}
