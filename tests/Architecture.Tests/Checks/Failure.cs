namespace MyBank.Architecture.Tests;

/// <summary>
/// One broken rule: the file it was found in (a path from the repository root, written with '/'),
/// what was found there, and the ADR point it breaks (SK1 R10).
/// </summary>
public sealed record Failure(string File, string Found, string AdrPoint)
{
    public override string ToString() => $"{File}: {Found} ({AdrPoint})";
}
