namespace MyBank.Contract.Tests;

/// <summary>
/// The backends that exist, each with its test backend. The contract tests that call the bank run once for each (CH1
/// R29, CH3 R36).
/// </summary>
public static class Backends
{
    private static readonly Dictionary<string, Func<Task<ITestBackend>>> TestBackends = new()
    {
        ["fineract"] = FineractTestBackend.Start,
    };

    public static IEnumerable<string> All => TestBackends.Keys;

    public static Task<ITestBackend> Start(string backend) => TestBackends[backend]();
}
