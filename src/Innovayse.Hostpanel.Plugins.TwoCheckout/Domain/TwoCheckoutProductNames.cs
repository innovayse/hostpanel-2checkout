namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>Makes the product name the payer sees on the hosted checkout from the host's description.</summary>
internal static class TwoCheckoutProductNames
{
    /// <summary>The longest product name this plugin sends; a longer text is cut here.</summary>
    public const int MaxLength = 100;

    /// <summary>The start of the name used when the host gives no description.</summary>
    private const string InvoicePrefix = "Invoice ";

    /// <summary>The character that separates the products of a buy link, which a name must never contain.</summary>
    private const char ProductSeparator = ';';

    /// <summary>Makes the product name.</summary>
    /// <param name="description">The host's free-form description; may be <see langword="null"/> or blank.</param>
    /// <param name="orderNumber">
    /// The host's order number, used when there is no description; already checked by
    /// <see cref="TwoCheckoutIdentifiers.ExternalReferenceFor"/>.
    /// </param>
    /// <returns>
    /// A single line of at most <see cref="MaxLength"/> characters with no control character and no <c>;</c>.
    /// </returns>
    public static string For(string? description, string orderNumber)
    {
        var name = Clean(description);
        return name.Length > 0 ? name : Clean(InvoicePrefix + orderNumber);
    }

    /// <summary>Turns a text into one safe line and cuts it to <see cref="MaxLength"/>.</summary>
    /// <param name="text">The text; may be <see langword="null"/>.</param>
    /// <returns>
    /// The text with control characters and the product separator replaced by spaces, trimmed and cut, never in the
    /// middle of a surrogate pair.
    /// </returns>
    private static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var line = new string(text.Select(c => char.IsControl(c) || c == ProductSeparator ? ' ' : c).ToArray()).Trim();
        if (line.Length > MaxLength)
        {
            line = line[..MaxLength];
        }

        if (line.Length > 0 && char.IsHighSurrogate(line[^1]))
        {
            line = line[..^1];
        }

        return line.Trim();
    }
}
