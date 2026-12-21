namespace MyBank.Contract.Tests;

/// <summary>
/// The backends that the contract tests run against, once each (CH1 R29). With CH1 there is none, and they run once,
/// against a bank-api that has no backend.
/// </summary>
public static class Backends
{
    public const string None = "none";

    public static IEnumerable<string> All { get; } = [None];

    /// <summary>The configuration that gives bank-api a backend. None for a bank-api with no backend.</summary>
    public static IReadOnlyDictionary<string, string> Variables(string backend) =>
        backend == None ? new Dictionary<string, string>() : throw new ArgumentException($"No backend {backend}.", nameof(backend));
}
