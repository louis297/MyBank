namespace MyBank.Testing;

/// <summary>
/// The test databases of one run on one test server (SK2 R26 and R27): one shared database, made when it is
/// first asked for, and fresh ones that a test asks for. Disposing drops every database it made that still
/// exists.
/// </summary>
public sealed class TestDatabases(TestServer server) : IAsyncDisposable
{
    public const string NamePrefix = "MyBankTest_";

    public TestServer Server { get; } = server;

    /// <summary>The run's shared test database, the same every time it is asked for.</summary>
    public Task<TestDatabase> Shared() => throw new NotImplementedException();

    /// <summary>A database of the test's own, dropped when the test lets it go.</summary>
    public Task<TestDatabase> Fresh(bool empty = false) => throw new NotImplementedException();

    public ValueTask DisposeAsync() => throw new NotImplementedException();
}
