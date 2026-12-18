namespace MyBank.Testing;

/// <summary>
/// What one test project's run shares: its test server, and the test databases made on it. A test project ends
/// the run from a fixture of its own that runs once, after its last test (SK2 R27).
/// </summary>
public static class TestRun
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static TestServer? _server;

    /// <summary>The run's test server, got on first use and the same after.</summary>
    public static async Task<TestServer> Server()
    {
        await Gate.WaitAsync();
        try
        {
            return _server ??= await TestServer.StartAsync(
                Environment.GetEnvironmentVariable(TestServer.VariableName),
                TestServer.AnswerLimit);
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>The run's shared test database (SK2 R26).</summary>
    public static Task<TestDatabase> SharedDatabase() => throw new NotImplementedException();

    /// <summary>A fresh test database for one test, dropped when the test lets it go (SK2 R26).</summary>
    public static Task<TestDatabase> FreshDatabase(bool empty = false) => throw new NotImplementedException();

    /// <summary>Ends the run: drops every database it made that still exists, and removes a container it started.</summary>
    public static async Task End()
    {
        await Gate.WaitAsync();
        try
        {
            if (_server is not null)
            {
                await _server.DisposeAsync();
                _server = null;
            }
        }
        finally
        {
            Gate.Release();
        }
    }
}
