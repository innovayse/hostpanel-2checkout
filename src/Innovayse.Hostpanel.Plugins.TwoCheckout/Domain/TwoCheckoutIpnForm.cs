using System.Text;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// The fields of an Instant Payment Notification, in the order 2Checkout sent them. The order and the repeated names
/// (<c>IPN_PID[]</c>) matter, because the signature is made over the values in that order.
/// </summary>
internal sealed class TwoCheckoutIpnForm
{
    /// <summary>Initializes a new instance of the <see cref="TwoCheckoutIpnForm"/> class.</summary>
    /// <param name="fields">The fields as sent, with their decoded names and values.</param>
    private TwoCheckoutIpnForm(IReadOnlyList<KeyValuePair<string, string>> fields)
    {
        Fields = fields;
    }

    /// <summary>Gets the fields as sent, in order, with a repeated name kept every time.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Fields { get; }

    /// <summary>Reads the <c>application/x-www-form-urlencoded</c> body of a notification.</summary>
    /// <param name="body">The raw request body, UTF-8 form encoding; may be empty.</param>
    /// <returns>The form. A pair with an empty name is skipped.</returns>
    public static TwoCheckoutIpnForm Parse(ReadOnlySpan<byte> body)
    {
        var fields = new List<KeyValuePair<string, string>>();
        var text = Encoding.UTF8.GetString(body);
        foreach (var pair in text.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            var name = Decode(separator < 0 ? pair : pair[..separator]);
            var value = separator < 0 ? string.Empty : Decode(pair[(separator + 1)..]);
            if (name.Length > 0)
            {
                fields.Add(new KeyValuePair<string, string>(name, value));
            }
        }

        return new TwoCheckoutIpnForm(fields);
    }

    /// <summary>Gets the first value sent under a name.</summary>
    /// <param name="name">The name of the field.</param>
    /// <returns>The value, or <see langword="null"/> when the name was not sent.</returns>
    public string? First(string name)
    {
        foreach (var field in Fields)
        {
            if (string.Equals(field.Key, name, StringComparison.Ordinal))
            {
                return field.Value;
            }
        }

        return null;
    }

    /// <summary>Decodes one form-encoded token: <c>+</c> is a space, then percent escapes are resolved.</summary>
    /// <param name="token">The encoded name or value.</param>
    /// <returns>The decoded text; a malformed escape is left as it was written.</returns>
    private static string Decode(string token)
    {
        return Uri.UnescapeDataString(token.Replace('+', ' '));
    }
}
