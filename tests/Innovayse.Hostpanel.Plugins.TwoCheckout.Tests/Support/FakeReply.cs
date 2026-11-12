using System.Net;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>
/// One canned answer of the fake 2Checkout: a status and body, or a failure to raise instead of an answer.
/// </summary>
/// <param name="Status">The HTTP status to answer.</param>
/// <param name="Body">The body to answer.</param>
/// <param name="Failure">
/// The exception to raise instead of answering, or <see langword="null"/> to answer normally.
/// </param>
/// <param name="AnsweredFrom">
/// The address the answer comes from after a followed redirect, or <see langword="null"/> for the address asked.
/// </param>
/// <param name="BodyFailure">
/// The exception to raise while the body is read, as a cut connection does, or <see langword="null"/> for none.
/// </param>
/// <param name="AnnouncedLength">
/// The length the answer announces in its <c>Content-Length</c> header, whatever the body holds, or
/// <see langword="null"/> to announce the real length.
/// </param>
/// <param name="Unannounced">
/// Whether the body announces no length at all, as a chunked answer does, so only counting its bytes can limit it.
/// </param>
internal sealed record FakeReply(
    HttpStatusCode Status,
    string Body,
    Exception? Failure = null,
    Uri? AnsweredFrom = null,
    Exception? BodyFailure = null,
    long? AnnouncedLength = null,
    bool Unannounced = false);
