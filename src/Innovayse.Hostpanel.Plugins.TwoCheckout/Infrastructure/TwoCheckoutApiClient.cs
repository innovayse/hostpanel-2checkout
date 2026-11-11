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
/// Low-level HTTP client for the 2Checkout REST API 6.0 calls this plugin uses: the orders search and the refund of an order.
/// Every call carries the <c>X-Avangate-Authentication</c> header, computed from the merchant code, the current time and the
/// secret key. It turns every failure into a <see cref="TwoCheckoutApiException"/> and never logs or reports the secret key
/// or a response body.
/// </summary>
internal sealed class TwoCheckoutApiClient : ITwoCheckoutApi
{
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
    /// <exception cref="TwoCheckoutApiException">2Checkout refused the call, could not be reached, answered with something unreadable, or holds more orders than the page that was read.</exception>
    public async Task<IReadOnlyList<TwoCheckoutOrder>> FindOrdersAsync(string externalReference, TwoCheckoutMode mode, CancellationToken ct)
    {
        var path = TwoCheckoutEndpoints.OrderSearch(externalReference, mode, _time.GetUtcNow());
        var text = await SendAsync(HttpMethod.Get, path, TwoCheckoutOperations.FindOrders, null, ct);
        var list = Read<TwoCheckoutOrderListWire>(text, TwoCheckoutOperations.FindOrders);
        var items = list.Items
            ?? throw new TwoCheckoutApiException(TwoCheckoutOperations.FindOrders, TwoCheckoutFailureKind.UnreadableAnswer);

        // A list that says it holds more than was read would hide a complete order, so it is never used.
        if (list.Pagination?.Count > items.Count)
        {
            throw new TwoCheckoutApiException(TwoCheckoutOperations.FindOrders, TwoCheckoutFailureKind.IncompleteOrderList);
        }

        return items.Select(item => item.ToDomain()).ToList();
    }

    /// <inheritdoc/>
    /// <exception cref="TwoCheckoutApiException">2Checkout refused the call, could not be reached, answered with something unreadable, or said the refund was not registered.</exception>
    public async Task RefundOrderAsync(string refNo, long amountMinor, TwoCheckoutCurrency currency, string reason, CancellationToken ct)
    {
        var body = TwoCheckoutRequests.Refund(TwoCheckoutAmounts.ToDecimal(amountMinor, currency), reason);
        var text = await SendAsync(HttpMethod.Post, TwoCheckoutEndpoints.Refund(refNo), TwoCheckoutOperations.RefundOrder, body, ct);

        // 2Checkout answers a refund with a bare true or false; nothing else is taken for a confirmation.
        if (!Read<bool>(text, TwoCheckoutOperations.RefundOrder))
        {
            throw new TwoCheckoutApiException(TwoCheckoutOperations.RefundOrder, TwoCheckoutFailureKind.RefundNotDone);
        }
    }

    /// <summary>Sends an authenticated call and returns the body of a success answer.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path below the API address, with its query.</param>
    /// <param name="operation">What is being done, for the error message.</param>
    /// <param name="jsonBody">The JSON body, or <see langword="null"/> for none.</param>
    /// <param name="ct">Cancellation token of the caller; a cancellation the caller asked for stays a cancellation.</param>
    /// <returns>The response body text.</returns>
    /// <exception cref="TwoCheckoutApiException">2Checkout answered with a failure status, or could not be reached in time.</exception>
    private async Task<string> SendAsync(HttpMethod method, string path, string operation, string? jsonBody, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(TwoCheckoutEndpoints.BaseAddress + path));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
        request.Headers.TryAddWithoutValidation(AuthenticationHeader, AuthenticationValue());
        if (jsonBody is not null)
        {
            request.Content = new StringContent(jsonBody, Encoding.UTF8, JsonMediaType);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(RequestTimeout);
        try
        {
            using var response = await _http.SendAsync(request, timeout.Token);
            var text = await response.Content.ReadAsStringAsync(timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                return text;
            }

            throw Failure(operation, response.StatusCode, text);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            // Only the timeout fired: the caller did not cancel.
            _logger.LogWarning("2Checkout {Operation} timed out", operation);
            throw new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.Transport, innerException: ex);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("2Checkout {Operation} could not reach 2Checkout: {Reason}", operation, ex.GetType().Name);
            throw new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.Transport, innerException: ex);
        }
    }

    /// <summary>Builds the value of the authentication header for a call made now.</summary>
    /// <returns>The merchant code, the request time and the hash, in the form 2Checkout expects.</returns>
    private string AuthenticationValue()
    {
        var date = _time.GetUtcNow().UtcDateTime.ToString(AuthenticationDateFormat, CultureInfo.InvariantCulture);
        var hash = TwoCheckoutSignatures.ForApi(_options.MerchantCode, date, _options.SecretKey);
        return $"code=\"{_options.MerchantCode}\" date=\"{date}\" hash=\"{hash}\" algo=\"{HashAlgorithm}\"";
    }

    /// <summary>Builds the exception for a failure answer, taking only the error code from the body.</summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="httpStatus">The HTTP status.</param>
    /// <param name="text">The response body text; read for the one safe field and discarded.</param>
    /// <returns>The exception.</returns>
    private TwoCheckoutApiException Failure(string operation, HttpStatusCode httpStatus, string text)
    {
        string? code = null;
        try
        {
            code = JsonSerializer.Deserialize<TwoCheckoutErrorWire>(text, JsonOptions)?.ErrorCode;
        }
        catch (JsonException)
        {
            // An HTML or empty error page: the status alone is reported.
        }

        _logger.LogWarning("2Checkout {Operation} answered HTTP {Status} {ErrorCode}", operation, (int)httpStatus, code);
        return new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.Refused, httpStatus, code);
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
        catch (JsonException ex)
        {
            throw new TwoCheckoutApiException(operation, TwoCheckoutFailureKind.UnreadableAnswer, innerException: ex);
        }
    }
}
