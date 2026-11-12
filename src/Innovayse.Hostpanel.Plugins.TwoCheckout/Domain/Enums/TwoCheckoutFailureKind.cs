namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

/// <summary>
/// Why a call to 2Checkout failed, so a caller can tell a refusal from an outage, an unreadable answer and a refund
/// that did not happen. Values start at 1.
/// </summary>
internal enum TwoCheckoutFailureKind
{
    /// <summary>The call got no usable response: a timeout or a broken connection.</summary>
    Transport = 1,

    /// <summary>2Checkout answered with a failure status.</summary>
    Refused = 2,

    /// <summary>
    /// 2Checkout answered with success, but the answer is not the JSON the call promises, or is too large to read.
    /// </summary>
    UnreadableAnswer = 3,

    /// <summary>
    /// The list of orders may hold more entries than the page that was read, so it is incomplete and cannot be trusted.
    /// </summary>
    IncompleteOrderList = 4,

    /// <summary>
    /// 2Checkout answered the refund call with success, but said the refund was not registered, so no money goes back.
    /// </summary>
    RefundNotDone = 5,

    /// <summary>
    /// The answer came from another address than the 2Checkout API, because a redirect was followed. Nothing from it is
    /// read, and whether the call was carried out is not known.
    /// </summary>
    UnexpectedAddress = 6,
}
