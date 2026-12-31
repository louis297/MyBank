using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The name of the package that a batch is loaded from (MG5 R9): the SHA-256 of its control file, as 64 hexadecimal digits in lower case. The core knows nothing
/// else of a package, and tells one from another by it.
/// </summary>
public sealed record PackageName
{
    private const int Digits = 64;

    /// <summary>How many of its digits a log entry has.</summary>
    private const int DigitsInTheLog = 12;

    private PackageName(string value) => Value = value;

    public string Value { get; }

    /// <summary>The name of the text, or false when the text is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out PackageName? name)
    {
        name = text is { Length: Digits } && text.All(char.IsAsciiHexDigitLower) ? new PackageName(text) : null;
        return name is not null;
    }

    /// <summary>The name of the text. Throws when the text is none.</summary>
    public static PackageName Of(string text) =>
        TryOf(text, out var name) ? name : throw new ArgumentException($"The name of a package is {Digits} hexadecimal digits in lower case.", nameof(text));

    /// <summary>The first digits, for a log entry.</summary>
    public string ToLogText() => Value[..DigitsInTheLog];

    public override string ToString() => Value;
}
