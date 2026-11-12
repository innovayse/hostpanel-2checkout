namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>A handler that never answers, so a test can let the clock run out the timeout of a call.</summary>
internal sealed class HangingHttpMessageHandler : HttpMessageHandler
{
    /// <summary>Waits until the call is cancelled, which is what the timeout does.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token that the timeout cancels.</param>
    /// <returns>Never returns normally.</returns>
    /// <exception cref="TaskCanceledException">The call was cancelled.</exception>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return new HttpResponseMessage();
    }
}
