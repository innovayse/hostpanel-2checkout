using System.Net;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Application.Exceptions;

/// <summary>The vendor failure: what its message shows and what it proves about the call.</summary>
public sealed class TwoCheckoutApiExceptionTests
{
    /// <summary>
    /// The exception says whether a failure proves that nothing was done: only a client error or a refund that was not
    /// registered does; a conflict can mean the call is still in progress.
    /// </summary>
    /// <param name="kind">The name of the kind of failure.</param>
    /// <param name="status">The HTTP status, or zero for none.</param>
    /// <param name="expected">Whether the failure is a definite refusal.</param>
    [Theory]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 400, true)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 401, true)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 404, true)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 422, true)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 499, true)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 408, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 409, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 429, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 500, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 503, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.Refused), 302, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.Transport), 0, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.UnreadableAnswer), 0, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.IncompleteOrderList), 0, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.UnexpectedAddress), 0, false)]
    [InlineData(nameof(TwoCheckoutFailureKind.RefundNotDone), 0, true)]
    public void IsDefiniteRefusal_OnlyAProofThatNothingWasDone(string kind, int status, bool expected)
    {
        HttpStatusCode? httpStatus = status == 0 ? null : (HttpStatusCode)status;
        // The enum is internal and a public theory cannot take it as a parameter, so its name is parsed back here.
        var failure = Enum.Parse<TwoCheckoutFailureKind>(kind);

        var exception = new TwoCheckoutApiException(TwoCheckoutOperations.RefundOrder, failure, httpStatus);

        Assert.Equal(expected, exception.IsDefiniteRefusal);
    }

    /// <summary>The message names the operation, the reason and the code, and nothing else.</summary>
    [Fact]
    public void Message_NamesTheOperationTheReasonAndTheCode()
    {
        var ex = new TwoCheckoutApiException(
            TwoCheckoutOperations.FindOrders,
            TwoCheckoutFailureKind.Refused,
            HttpStatusCode.Forbidden,
            "FORBIDDEN");

        Assert.Equal("2Checkout find orders failed: HTTP 403 FORBIDDEN.", ex.Message);
    }

    /// <summary>A failure that is not a refusal has its own reason and no status.</summary>
    /// <param name="kind">The name of the kind of failure.</param>
    /// <param name="reason">The reason the message gives.</param>
    [Theory]
    [InlineData(nameof(TwoCheckoutFailureKind.Transport), "no usable response")]
    [InlineData(nameof(TwoCheckoutFailureKind.UnreadableAnswer), "unreadable answer")]
    [InlineData(nameof(TwoCheckoutFailureKind.IncompleteOrderList), "the list of orders is incomplete")]
    [InlineData(nameof(TwoCheckoutFailureKind.RefundNotDone), "the refund was not registered")]
    [InlineData(nameof(TwoCheckoutFailureKind.UnexpectedAddress), "the answer came from another address")]
    public void Message_OtherKinds_GiveTheirReason(string kind, string reason)
    {
        // The enum is internal and a public theory cannot take it as a parameter, so its name is parsed back here.
        var failure = Enum.Parse<TwoCheckoutFailureKind>(kind);

        var ex = new TwoCheckoutApiException(TwoCheckoutOperations.RefundOrder, failure);

        Assert.Equal($"2Checkout refund order failed: {reason}.", ex.Message);
    }

    /// <summary>A kind that is not defined is refused, so a new kind can never get a made-up reason.</summary>
    [Fact]
    public void Constructor_UndefinedKind_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new TwoCheckoutApiException(TwoCheckoutOperations.RefundOrder, (TwoCheckoutFailureKind)99));
    }
}
