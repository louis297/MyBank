using Microsoft.Extensions.Logging;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>A logger that does something of the test's once so many pages have committed: each logs one entry of level Debug then (PE2 R32).</summary>
public sealed class AfterPages<T>(int pages, Func<Task> then) : ILogger<T>
{
    private int _seen;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (logLevel == LogLevel.Debug && ++_seen == pages)
        {
            then().GetAwaiter().GetResult();
        }
    }
}
