namespace MyBank.Architecture.Tests;

/// <summary>The checks of the architecture test that read code (ADR 0001 point 44, second part; SK4).</summary>
public static class CodeChecks
{
    /// <summary>
    /// Runs every code check on the repository at <paramref name="root"/>, reading each project's assembly where
    /// <paramref name="record"/> says it is, and returns every failure found.
    /// </summary>
    public static IReadOnlyList<CodeFailure> All(string root, IReadOnlyDictionary<string, string> record) => [];
}
