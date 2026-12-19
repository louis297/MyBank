namespace MyBank.Architecture.Tests;

/// <summary>
/// A rule of SK4 broken in code (SK4 R11): the project's file, the type whose code it is (by its full name), the
/// thing found there (a type, a member with its declaring type, or a name of SK4 R6) and the ADR point. For code
/// in a method body, also the source file, as a path from the root, and the line, when the symbols give them.
/// A failure of SK4 R2 names no type.
/// </summary>
public sealed record CodeFailure(
    string File,
    string? Type,
    string Thing,
    string AdrPoint,
    string? Source = null,
    int? Line = null)
{
    /// <summary>What was found, as one sentence.</summary>
    public string Found =>
        (Type is null ? Thing : $"{Type} names {Thing}")
        + (Source is null ? string.Empty : $" ({Source} line {Line})");

    /// <summary>The failure in the form of SK1 R10.</summary>
    public Failure ToFailure() => new(File, Found, AdrPoint);

    /// <summary>The same failure without its source file and line.</summary>
    public CodeFailure WithoutPlace() => this with { Source = null, Line = null };

    public override string ToString() => ToFailure().ToString();
}
