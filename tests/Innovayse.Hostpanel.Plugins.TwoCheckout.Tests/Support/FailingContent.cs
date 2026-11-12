using System.Net;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>
/// An HTTP body that raises an exception when it is read, as a connection cut in the middle of it does.
/// </summary>
internal sealed class FailingContent : HttpContent
{
    /// <summary>The exception raised when the body is read.</summary>
    private readonly Exception _failure;

    /// <summary>Initializes the body.</summary>
    /// <param name="failure">The exception raised when the body is read.</param>
    public FailingContent(Exception failure)
    {
        _failure = failure;
    }

    /// <inheritdoc/>
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        return Task.FromException(_failure);
    }

    /// <inheritdoc/>
    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}
