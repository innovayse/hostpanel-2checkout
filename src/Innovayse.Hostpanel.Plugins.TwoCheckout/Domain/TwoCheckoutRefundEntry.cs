using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>What the plugin recorded about one refund of the host, under the host's refund id.</summary>
/// <param name="Progress">How far the refund got.</param>
/// <param name="AmountMinor">
/// The amount of the refund, in minor units, so a repeat under the same id for another amount is noticed.
/// </param>
/// <param name="Attempt">
/// The number of the attempt the record belongs to, from 1; a new attempt of the same refund id gets a higher one.
/// </param>
/// <param name="Reference">
/// The gateway reference of the refund; set only when <paramref name="Progress"/> is
/// <see cref="TwoCheckoutRefundProgress.Done"/>.
/// </param>
internal sealed record TwoCheckoutRefundEntry(
    TwoCheckoutRefundProgress Progress,
    long AmountMinor,
    int Attempt,
    string? Reference);
