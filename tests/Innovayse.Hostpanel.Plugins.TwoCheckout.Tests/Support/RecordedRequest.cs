namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>One request the plugin sent to the fake 2Checkout, captured for assertions.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Host">The host the request was addressed to, for example <c>api.2checkout.com</c>.</param>
/// <param name="Path">The absolute path of the request, without the query.</param>
/// <param name="Query">
/// The query string of the request including the leading question mark; empty when there was none.
/// </param>
/// <param name="Headers">
/// Every request and content header, names compared without case, values joined with a comma.
/// </param>
/// <param name="Body">The request body text; empty when there was none.</param>
internal sealed record RecordedRequest(
    HttpMethod Method,
    string Host,
    string Path,
    string Query,
    IReadOnlyDictionary<string, string> Headers,
    string Body);
