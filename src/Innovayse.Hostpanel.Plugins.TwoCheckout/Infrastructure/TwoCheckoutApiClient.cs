using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure.Dtos;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure;

/// <summary>
/// Low-level HTTP client for the 2Checkout REST API 6.0 calls this plugin uses: the orders search and the refund of an
/// order. Every call carries the <c>X-Avangate-Authentication</c> header, computed from the merchant code, the current
/// time and the secret key. It turns every failure into a <see cref="TwoCheckoutApiException"/> and never logs or
/// reports the secret key or a response body.
/// </summary>
internal sealed class TwoCheckoutApiClient : ITwoCheckoutApi
{
    /// <summary>
    /// The most bytes of one answer this client reads, 4 MiB. A page of 100 orders is far below it; a larger answer is
    /// not read at all.
    /// </summary>
    public const int MaxResponseBytes = 4 * 1024 * 1024;

    /// <summary>The media type of every request body and of the answer this plugin asks for.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>The header that authenticates a REST API call.</summary>
    private const string AuthenticationHeader = "X-Avangate-Authentication";

    /// <summary>The hash algorithm named in the authentication header; the hash is an HMAC-SHA256.</summary>
    private const string HashAlgorithm = "sha256";

    /// <summary>The format of the request time in the authentication header, in UTC.</summary>
    private const string AuthenticationDateFormat = "yyyy-MM-dd HH:mm:ss";

    /// <summary>How many bytes of an answer are read from the connection at a time.</summary>
    private const int ReadChunkBytes = 8192;

    /// <summary>The longest one call to 2Checkout may take before it counts as a transport failure.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>The address of the 2Checkout API, which every answer must come from.</summary>
    private static readonly Uri ApiAddress = new(TwoCheckoutEndpoints.BaseAddress);

    /// <summary>
    /// How the JSON answers of 2Checkout are read: names are given on the wire records, and a number sent as text is
    /// read as a number, because the amounts of an order are JSON numbers that some answers write as strings.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    /// <summary>HTTP client used for every call to 2Checkout.</summary>
    private readonly HttpClient _http;

    /// <summary>The merchant code and the secret key.</summary>
    private readonly TwoCheckoutClientOptions _options;

    /// <summary>Gives the current time, which signs every call, bounds the search and times each call out.</summary>
    private readonly TimeProvider _time;

    /// <summary>Structured logger; the key and bodies are never logged.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">HTTP client used for every call.</param>
    /// <param name="options">The merchant code and secret key.</param>
    /// <param name="time">Gives the current time.</param>
    /// <param name="logger">Structured logger.</param>
    public TwoCheckoutApiClient(HttpClient http, TwoCheckoutClientOptions options, TimeProvider time, ILogger logger)
    {
        _http = http;
        _options = options;
        _time = time;
        _logger = logger;
    }

    /// <inheritdoc/>
    /// <exception cref="TwoCheckoutApiException">
    /// 2Checkout refused the call, could not be reached, answered with something unreadable, or holds more orders than
    /// the page that was read.
    /// </exception>
    public async Task<IReadOnlyList<TwoCheckoutOrder>> FindOrdersAsync(
        string externalReference,
        TwoCheckoutMode mode,
        CancellationToken ct)
    {
        var path = TwoCheckoutEndpoints.OrderSearch(externalReference, mode, _time.GetUtcNow());
        var text = await SendAsync(HttpMethod.Get, path, TwoCheckoutOperations.FindOrders, null, ct);
        var list = Read<TwoCheckoutOrderListWire>(text, TwoCheckoutOperations.FindOrders);
        var items = list.Items
            ?? throw new TwoCheckoutApiException(
                TwoCheckoutOperations.FindOrders,
                TwoCheckoutFailureKind.UnreadableAnswer);

        // A list that says it holds more than was read, or that is full and says nothing, may hide a complete order.
        var incomplete = list.Pagination?.Count is { } total
            ? total > items.Count
            : items.Count >= TwoCheckoutEndpoints.OrdersPerPage;
        if (incomplete)
        {
            throw new TwoCheckoutApiException(
                TwoCheckoutOperations.FindOrders,
                TwoCheckoutFailureKind.IncompleteOrderList);
        }

        return items.Select(item => item.ToDomain()).ToList();
    }

    /// <inheritdoc/>
    /// <exception cref="TwoCheckoutApiException">
    /// 2Checkout refused the call, could not be reached, answered unreadably, or said the refund was not registered.
    /// </exception>
    public async Task RefundOrderAsync(
        string refNo,
        long amountMinor,
        TwoCheckoutCurrency currency,
        string reason,
        CancellationToken ct)
    {
        var body = TwoCheckoutRequests.Refund(TwoCheckoutAmounts.ToDecimal(amountMinor, currency), reason);
        var path = TwoCheckoutEndpoints.Refund(refNo);
        var text = await SendAsync(HttpMethod.Post, path, TwoCheckoutOperations.RefundOrder, body, ct);

        // 2Checkout answers a refund with a bare true or false; nothing else is taken for a confirmation.
        if (!Read<bool>(text, TwoCheckoutOperations.RefundOrder))
        {
            throw new TwoCheckoutApiException(TwoCheckoutOperations.RefundOrder, TwoCheckoutFailureKind.RefundNotDone);
        }
    }

    /// <summary>Reads a success body into the value it carries.</summary>
    /// <typeparam name="T">The wire shape of the body.</typeparam>
    /// <param name="text">The response body text.</param>
    /// <param name="operation">What was being done, for the error message.</param>
    /// <returns>The value.</returns>
    /// <exception cref="TwoCheckoutApiException">The body is not the JSON the call promises.</exception>
    private static T Read<T>(string text, string operation)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(text, JsonOptions)
                ?? throw new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.UnreadableAnswer);
        }
        catch (JsonException)
        {
            // The parser's exception is not kept: its text can echo part of the answer, which is never repeated.
            throw new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.UnreadableAnswer);
        }
    }

    /// <summary>
    /// Reads the body of an answer, never more than <see cref="MaxResponseBytes"/> bytes of it. The answer arrives with
    /// its headers read only (see <see cref="SendAsync"/>), so the body is still on the wire when this starts: a body
    /// that announces more than the cap is refused without a byte of it being read, and one that announces nothing, or
    /// less, is read in steps and abandoned as soon as it passes the cap.
    /// </summary>
    /// <param name="content">The content of the response.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The body text, or <see langword="null"/> when the body is larger than the cap and was not read.
    /// </returns>
    private static async Task<string?> ReadBodyAsync(HttpContent content, CancellationToken ct)
    {
        // The announced length is only the server's word, so the count of the bytes read below stays the real limit.
        if (content.Headers.ContentLength > MaxResponseBytes)
        {
            return null;
        }

        await using var stream = await content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[ReadChunkBytes];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    /// <summary>Sends an authenticated call and returns the body of a success answer.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path below the API address, with its query.</param>
    /// <param name="operation">What is being done, for the error message.</param>
    /// <param name="jsonBody">The JSON body, or <see langword="null"/> for none.</param>
    /// <param name="ct">Cancellation token of the caller; a cancellation the caller asked for stays one.</param>
    /// <returns>The response body text.</returns>
    /// <exception cref="TwoCheckoutApiException">
    /// 2Checkout answered with a failure status or with a body over the cap, or could not be reached in time.
    /// </exception>
    private async Task<string> SendAsync(
        HttpMethod method,
        string path,
        string operation,
        string? jsonBody,
        CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(TwoCheckoutEndpoints.BaseAddress + path));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
        request.Headers.TryAddWithoutValidation(AuthenticationHeader, AuthenticationValue());
        if (jsonBody is not null)
        {
            request.Content = new StringContent(jsonBody, Encoding.UTF8, JsonMediaType);
        }

        // The deadline runs on the injected clock, so a test can end it without waiting.
        using var deadline = new CancellationTokenSource(RequestTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        try
        {
            using var response = await _http.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                linked.Token);

            // The host's HTTP client follows redirects, and a followed redirect carries the authentication header along
            // (and the body, for a 307 or 308), so an answer from any other address is refused unread.
            if (!IsApiAddress(response.RequestMessage?.RequestUri))
            {
                _logger.LogWarning("2Checkout {Operation} was answered from another address", operation);
                throw new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.UnexpectedAddress);
            }

            var text = await ReadBodyAsync(response.Content, linked.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw Failure(operation, response.StatusCode, text);
            }

            return text
                ?? throw new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.UnreadableAnswer);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Only the timeout fired: the caller did not cancel.
            _logger.LogWarning("2Checkout {Operation} timed out", operation);
            throw new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.Transport);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            // A connection cut while the body is read raises an IOException, not an HttpRequestException. Only the type
            // of the exception is kept, in the log and nowhere else: its text can name the upstream host and port.
            _logger.LogWarning(
                "2Checkout {Operation} could not reach 2Checkout: {Reason}",
                operation,
                ex.GetType().Name);
            throw new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.Transport);
        }
    }

    /// <summary>
    /// Tells whether an answer was given by the 2Checkout API itself: the same scheme, host and port.
    /// </summary>
    /// <param name="answeredFrom">
    /// The address the answered request was finally sent to, or <see langword="null"/>.
    /// </param>
    /// <returns><see langword="true"/> when the address is the API address.</returns>
    private static bool IsApiAddress(Uri? answeredFrom)
    {
        return answeredFrom is not null
            && answeredFrom.Scheme == ApiAddress.Scheme
            && string.Equals(answeredFrom.Host, ApiAddress.Host, StringComparison.OrdinalIgnoreCase)
            && answeredFrom.Port == ApiAddress.Port;
    }

    /// <summary>Builds the value of the authentication header for a call made now.</summary>
    /// <returns>The merchant code, the request time and the hash, in the form 2Checkout expects.</returns>
    private string AuthenticationValue()
    {
        var date = _time.GetUtcNow().UtcDateTime.ToString(AuthenticationDateFormat, CultureInfo.InvariantCulture);
        var hash = TwoCheckoutSignatures.ForApi(_options.MerchantCode, date, _options.SecretKey);
        return $"code=\"{_options.MerchantCode}\" date=\"{date}\" hash=\"{hash}\" algo=\"{HashAlgorithm}\"";
    }

    /// <summary>
    /// Builds the exception for a failure answer, taking only the error code from the body, and only when it is a plain
    /// code of capital letters, digits and underscores.
    /// </summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="httpStatus">The HTTP status.</param>
    /// <param name="text">The response body text, or <see langword="null"/> when it was over the cap.</param>
    /// <returns>The exception.</returns>
    private TwoCheckoutApiException Failure(string operation, HttpStatusCode httpStatus, string? text)
    {
        string? code = null;
        if (text is not null)
        {
            try
            {
                var candidate = JsonSerializer.Deserialize<TwoCheckoutErrorWire>(text, JsonOptions)?.ErrorCode;
                code = TwoCheckoutIdentifiers.IsErrorCode(candidate) ? candidate : null;
            }
            catch (JsonException)
            {
                // An HTML or empty error page: the status alone is reported.
            }
        }

        _logger.LogWarning(
            "2Checkout {Operation} answered HTTP {Status} {ErrorCode}",
            operation,
            (int)httpStatus,
            code);
        return new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.Refused, httpStatus, code);
    }
}
