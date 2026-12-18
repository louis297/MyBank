namespace MyBank.Testing;

/// <summary>
/// What one test project's run shares: its test server, and the test databases made on it. A test project ends
/// the run from a fixture of its own that runs once, after its last test (SK2 R27).
/// </summary>
public static class TestRun
{
    /// <summary>The run's test server, got on first use and the same after.</summary>
    public static Task<TestServer> Server() => throw new NotImplementedException();

    /// <summary>Ends the run: removes a container it started.</summary>
    public static Task End() => throw new NotImplementedException();
}
