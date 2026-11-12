using System.Net;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;

/// <summary>
/// A call to 2Checkout failed: 2Checkout refused it, answered with something unreadable, did not answer, or said the
/// refund was not registered. The message names the operation, the kind of failure, the HTTP status and 2Checkout's
/// error code, and nothing else: no response body, no credential and no payer data. It never carries the exception that
/// caused it, because the text of a transport exception can name the upstream host and port, and an inner exception
/// travels with the failure into every log and error report that prints it.
/// </summary>
internal sealed class TwoCheckoutApiException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="operation">What was being done, one of <see cref="TwoCheckoutOperations"/>.</param>
    /// <param name="kind">Why the call failed.</param>
    /// <param name="httpStatus">The HTTP status, or <see langword="null"/> when there was none.</param>
    /// <param name="errorCode">2Checkout's error code, or <see langword="null"/> when it gave none.</param>
    public TwoCheckoutApiException(
        string operation,
        TwoCheckoutFailureKind kind,
        HttpStatusCode? httpStatus = null,
        string? errorCode = null)
        : base(BuildMessage(operation, kind, httpStatus, errorCode))
    {
        Kind = kind;
        HttpStatus = httpStatus;
        ErrorCode = errorCode;
    }

    /// <summary>Gets why the call failed.</summary>
    public TwoCheckoutFailureKind Kind { get; }

    /// <summary>Gets the HTTP status, or <see langword="null"/> when there was none.</summary>
    public HttpStatusCode? HttpStatus { get; }

    /// <summary>Gets 2Checkout's error code (for example <c>INVALID_CUSTOMER</c>), or <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>
    /// Gets whether the failure proves that the call changed nothing at 2Checkout: it said the refund was not
    /// registered, or it refused the call with a client error. A timeout, a conflict (which can mean the call is
    /// already in progress), a server error, a throttled call, an unreadable answer and an answer from another address
    /// prove nothing, because the call may have been carried out. That a client error means nothing was refunded is an
    /// assumption about 2Checkout, listed in the README.
    /// </summary>
    public bool IsDefiniteRefusal =>
        Kind == TwoCheckoutFailureKind.RefundNotDone
        || (Kind == TwoCheckoutFailureKind.Refused
            && HttpStatus is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError
            and not HttpStatusCode.RequestTimeout
            and not HttpStatusCode.Conflict
            and not HttpStatusCode.TooManyRequests);

    /// <summary>Builds the message from the parts that are safe to show.</summary>
    /// <param name="operation">What was being done.</param>
    /// <param name="kind">Why the call failed.</param>
    /// <param name="httpStatus">The HTTP status, or <see langword="null"/>.</param>
    /// <param name="errorCode">2Checkout's error code, or <see langword="null"/>.</param>
    /// <returns>The message.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined failure kind.</exception>
    private static string BuildMessage(
        string operation,
        TwoCheckoutFailureKind kind,
        HttpStatusCode? httpStatus,
        string? errorCode)
    {
        var reason = kind switch
        {
            TwoCheckoutFailureKind.Transport => "no usable response",
            TwoCheckoutFailureKind.Refused => $"HTTP {(int?)httpStatus}",
            TwoCheckoutFailureKind.UnreadableAnswer => "unreadable answer",
            TwoCheckoutFailureKind.IncompleteOrderList => "the list of orders is incomplete",
            TwoCheckoutFailureKind.RefundNotDone => "the refund was not registered",
            TwoCheckoutFailureKind.UnexpectedAddress => "the answer came from another address",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a defined failure kind."),
        };
        var code = string.IsNullOrEmpty(errorCode) ? string.Empty : $" {errorCode}";
        return $"2Checkout {operation} failed: {reason}{code}.";
    }
}
