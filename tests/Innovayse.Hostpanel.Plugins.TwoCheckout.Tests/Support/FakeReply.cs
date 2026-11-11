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
internal sealed record FakeReply(HttpStatusCode Status, string Body, Exception? Failure = null);
