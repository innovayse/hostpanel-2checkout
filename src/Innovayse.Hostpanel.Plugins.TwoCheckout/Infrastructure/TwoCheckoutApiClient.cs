using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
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
/// reports the secret key or a response body. The bounded call, the bounded read and the check of the answering host
/// are the shared <see cref="PluginHttp"/>.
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

    /// <summary>Gives the current time, which signs every call and bounds the search.</summary>
    private readonly TimeProvider _time;

    /// <summary>The shared helper that bounds every call and every body read; it runs on the same clock.</summary>
    private readonly PluginHttp _plugin;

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
        _plugin = new PluginHttp(time);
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
    /// <remarks>
    /// An answer 2Checkout gives for a reference number it does not know (HTTP 404) is no order, not a failure: the
    /// caller decides what a missing order means.
    /// </remarks>
    /// <exception cref="TwoCheckoutApiException">
    /// 2Checkout refused the call for any other reason, could not be reached, or answered with something unreadable.
    /// </exception>
    public async Task<TwoCheckoutOrder?> GetOrderAsync(string refNo, CancellationToken ct)
    {
        string text;
        try
        {
            text = await SendAsync(
                HttpMethod.Get, TwoCheckoutEndpoints.Order(refNo), TwoCheckoutOperations.GetOrder, null, ct);
        }
        catch (TwoCheckoutApiException ex)
            when (ex is { Kind: TwoCheckoutFailureKind.Refused, HttpStatus: HttpStatusCode.NotFound })
        {
            return null;
        }

        return Read<TwoCheckoutOrderWire>(text, TwoCheckoutOperations.GetOrder).ToDomain();
    }

    /// <inheritdoc/>
    /// <exception cref="TwoCheckoutApiException">
    /// 2Checkout refused the credentials, could not be reached, or answered with something that is not an order list.
    /// </exception>
    public async Task CheckCredentialsAsync(CancellationToken ct)
    {
        var text = await SendAsync(
            HttpMethod.Get, TwoCheckoutEndpoints.CredentialsProbe, TwoCheckoutOperations.CheckCredentials, null, ct);
        _ = Read<TwoCheckoutOrderListWire>(text, TwoCheckoutOperations.CheckCredentials).Items
            ?? throw new TwoCheckoutApiException(
                TwoCheckoutOperations.CheckCredentials,
                TwoCheckoutFailureKind.UnreadableAnswer);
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
    /// Reads the body of an answer, never more than <see cref="MaxResponseBytes"/> bytes of it, with the bounded read
    /// of the shared helper: a body that announces more than the cap is refused without a byte of it being read, and
    /// one that announces nothing, or less, is read in steps and abandoned as soon as it passes the cap.
    /// </summary>
    /// <param name="response">The response, whose headers have arrived.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The body text, or <see langword="null"/> when the body is larger than the cap and was not read.
    /// </returns>
    /// <exception cref="PluginHttpException">
    /// The connection broke or the deadline passed while the body was read.
    /// </exception>
    private async Task<string?> ReadBodyAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var bytes = await _plugin.ReadBoundedAsync(response, MaxResponseBytes, RequestTimeout, ct);
            return Encoding.UTF8.GetString(bytes);
        }
        catch (PluginHttpException ex) when (ex.Fault == PluginHttpFault.TooLarge)
        {
            return null;
        }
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

        try
        {
            using var response = await _plugin.SendAsync(_http, request, RequestTimeout, ct);

            // The host's HTTP client may follow redirects, and a followed redirect carries the authentication header
            // along (and the body, for a 307 or 308), so an answer from any other address is refused unread.
            PluginHttp.EnsureFinalHost(response, ApiAddress);
            var text = await ReadBodyAsync(response, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw Failure(operation, response.StatusCode, text);
            }

            return text
                ?? throw new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.UnreadableAnswer);
        }
        catch (PluginHttpException fault)
        {
            throw FromFault(operation, fault.Fault);
        }
    }

    /// <summary>
    /// Turns a fault of the shared HTTP helper into this plugin's own exception, the one place the two are mapped. The
    /// fault carries no cause, so the log names the fault and nothing that was sent or received.
    /// </summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="fault">What the helper reports went wrong.</param>
    /// <returns>The exception.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="fault"/> is not one the shared helper raises here; an oversized body is handled by
    /// <see cref="ReadBodyAsync"/>.
    /// </exception>
    private TwoCheckoutApiException FromFault(string operation, PluginHttpFault fault)
    {
        _logger.LogWarning("2Checkout {Operation} failed: {Fault}", operation, fault);
        return fault switch
        {
            PluginHttpFault.UnexpectedHost =>
                new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.UnexpectedAddress),
            PluginHttpFault.Transport or PluginHttpFault.TimedOut =>
                new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.Transport),
            _ => throw new ArgumentOutOfRangeException(nameof(fault), fault, "Unknown HTTP fault."),
        };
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
