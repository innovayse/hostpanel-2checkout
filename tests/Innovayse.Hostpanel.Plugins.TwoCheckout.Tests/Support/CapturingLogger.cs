using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>
/// A logger that keeps every entry, so a test can prove that a line was written at the right level and that a secret
/// was not.
/// </summary>
/// <typeparam name="T">The category the logger belongs to.</typeparam>
internal sealed class CapturingLogger<T> : ILogger<T>
{
    /// <summary>Gets the entries written so far, in order.</summary>
    public List<(LogLevel Level, string Message)> Entries { get; } = new();

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    /// <inheritdoc/>
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        Entries.Add((logLevel, formatter(state, exception)));
    }
}
