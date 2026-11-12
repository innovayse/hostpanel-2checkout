namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>
/// A clock that always tells the same time, so a signed request and a search window can be asserted exactly.
/// </summary>
internal sealed class FixedTimeProvider : TimeProvider
{
    /// <summary>The time the clock tells.</summary>
    private readonly DateTimeOffset _now;

    /// <summary>Initializes the clock.</summary>
    /// <param name="now">The time the clock tells.</param>
    public FixedTimeProvider(DateTimeOffset now)
    {
        _now = now;
    }

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow()
    {
        return _now;
    }
}
