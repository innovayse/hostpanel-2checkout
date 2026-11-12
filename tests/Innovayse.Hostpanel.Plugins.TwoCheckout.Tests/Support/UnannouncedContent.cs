using System.Net;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>
/// An HTTP body that does not announce its length, as a chunked answer does, so the reader can only count the bytes as
/// they arrive.
/// </summary>
internal sealed class UnannouncedContent : HttpContent
{
    /// <summary>The bytes the body holds.</summary>
    private readonly byte[] _bytes;

    /// <summary>Initializes the body.</summary>
    /// <param name="text">The text the body holds, written as UTF-8.</param>
    public UnannouncedContent(string text)
    {
        _bytes = Encoding.UTF8.GetBytes(text);
    }

    /// <inheritdoc/>
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        return stream.WriteAsync(_bytes, 0, _bytes.Length);
    }

    /// <inheritdoc/>
    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}
