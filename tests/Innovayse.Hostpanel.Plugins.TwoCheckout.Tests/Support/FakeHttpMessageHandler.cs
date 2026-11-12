using System.Net;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>
/// The fake 2Checkout: answers canned bodies per method and path and records every request. A route with several
/// replies answers them in order and repeats the last one; a request to a route nobody set up fails the test loudly.
/// </summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    /// <summary>The queued replies per <c>METHOD path</c> route.</summary>
    private readonly Dictionary<string, Queue<FakeReply>> _routes = new();

    /// <summary>Gets every request received, in order.</summary>
    public List<RecordedRequest> Requests { get; } = new();

    /// <summary>Sets up the reply a route gives; later calls for the same route add to its sequence.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="status">The status to answer.</param>
    /// <param name="body">The body to answer.</param>
    public void Reply(HttpMethod method, string path, HttpStatusCode status, string body)
    {
        Enqueue(method, path, new FakeReply(status, body));
    }

    /// <summary>
    /// Sets up a route that raises an exception instead of answering, as a broken connection or a timeout does.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="failure">The exception to raise.</param>
    public void Fail(HttpMethod method, string path, Exception failure)
    {
        Enqueue(method, path, new FakeReply(HttpStatusCode.OK, string.Empty, failure));
    }

    /// <summary>
    /// Sets up a route whose answer comes from another address, as the answer of a followed redirect does.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="status">The status of the answer.</param>
    /// <param name="answeredFrom">The address the answer comes from.</param>
    /// <param name="body">The body to answer.</param>
    public void ReplyFromElsewhere(HttpMethod method, string path, HttpStatusCode status, Uri answeredFrom, string body)
    {
        Enqueue(method, path, new FakeReply(status, body, AnsweredFrom: answeredFrom));
    }

    /// <summary>Sets up a route whose body cannot be read to the end, as a connection cut in the middle does.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="failure">The exception raised while the body is read.</param>
    public void FailWhileReading(HttpMethod method, string path, Exception failure)
    {
        Enqueue(method, path, new FakeReply(HttpStatusCode.OK, string.Empty, BodyFailure: failure));
    }

    /// <summary>
    /// Sets up a route whose answer announces a length in its <c>Content-Length</c> header that its body does not have,
    /// so a reader that trusts the header can be told from one that counts the bytes.
    /// </summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="status">The status of the answer.</param>
    /// <param name="announcedLength">The length the answer announces, in bytes.</param>
    /// <param name="body">The body to answer.</param>
    public void ReplyAnnouncing(
        HttpMethod method,
        string path,
        HttpStatusCode status,
        long announcedLength,
        string body)
    {
        Enqueue(method, path, new FakeReply(status, body, AnnouncedLength: announcedLength));
    }

    /// <summary>Sets up a route whose answer announces no length, as a chunked answer does.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route, without the query.</param>
    /// <param name="status">The status of the answer.</param>
    /// <param name="body">The body to answer.</param>
    public void ReplyUnannounced(HttpMethod method, string path, HttpStatusCode status, string body)
    {
        Enqueue(method, path, new FakeReply(status, body, Unannounced: true));
    }

    /// <summary>Counts the requests received on a route.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route.</param>
    /// <returns>How many requests came.</returns>
    public int Count(HttpMethod method, string path)
    {
        return Requests.Count(r => r.Method == method && r.Path == path);
    }

    /// <summary>Answers a request from the canned routes and records it.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The canned response.</returns>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var uri = request.RequestUri
            ?? throw new InvalidOperationException("The plugin sent a request with no address.");
        var contentHeaders = request.Content?.Headers
            ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>();
        var headers = request.Headers.Concat(contentHeaders)
            .ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(request.Method, uri.Host, uri.AbsolutePath, uri.Query, headers, body));

        var key = $"{request.Method} {uri.AbsolutePath}";
        if (!_routes.TryGetValue(key, out var queue))
        {
            throw new InvalidOperationException($"The fake 2Checkout has no reply for {key}.");
        }

        var reply = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
        if (reply.Failure is not null)
        {
            throw reply.Failure;
        }

        // The real HTTP stack sets the request that was finally answered, which differs after a followed redirect.
        return new HttpResponseMessage(reply.Status)
        {
            RequestMessage = new HttpRequestMessage(request.Method, reply.AnsweredFrom ?? uri),
            Content = ContentOf(reply),
        };
    }

    /// <summary>Builds the body of a reply, with the length it announces.</summary>
    /// <param name="reply">The reply.</param>
    /// <returns>The body.</returns>
    private static HttpContent ContentOf(FakeReply reply)
    {
        HttpContent content;
        if (reply.BodyFailure is not null)
        {
            content = new FailingContent(reply.BodyFailure);
        }
        else if (reply.Unannounced)
        {
            content = new UnannouncedContent(reply.Body);
        }
        else
        {
            content = new StringContent(reply.Body, Encoding.UTF8, "application/json");
        }

        if (reply.AnnouncedLength is { } announced)
        {
            content.Headers.ContentLength = announced;
        }

        return content;
    }

    /// <summary>Adds a reply to the queue of a route.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The absolute path of the route.</param>
    /// <param name="reply">The reply.</param>
    private void Enqueue(HttpMethod method, string path, FakeReply reply)
    {
        var key = $"{method} {path}";
        if (!_routes.TryGetValue(key, out var queue))
        {
            queue = new Queue<FakeReply>();
            _routes[key] = queue;
        }

        queue.Enqueue(reply);
    }
}
