using Microsoft.Extensions.Logging;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>A logger that tells the test of each page that has committed: each logs one entry of level Debug then (PE2 R32).</summary>
internal sealed class EachPage<T>(Action committed) : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (logLevel == LogLevel.Debug)
        {
            committed();
        }
    }
}
