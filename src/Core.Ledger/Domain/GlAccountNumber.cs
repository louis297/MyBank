using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The number by which a GL account is named outside the ledger's tables (CL3 R8). The operator who opens the GL account gives it, it
/// is matched exactly, and no code reads anything from it: not a currency, not a type.
/// </summary>
public sealed record GlAccountNumber
{
    private const int Longest = 20;

    private GlAccountNumber(string value) => Value = value;

    public string Value { get; }

    /// <summary>The number of the text: 1 to 20 characters, each a capital letter of ASCII, a digit or a hyphen. False when it is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out GlAccountNumber? number)
    {
        number = text is { Length: >= 1 and <= Longest } && text.All(letter => char.IsAsciiLetterUpper(letter) || char.IsAsciiDigit(letter) || letter == '-')
            ? new GlAccountNumber(text)
            : null;
        return number is not null;
    }

    /// <summary>The number of the text. Throws when it is none.</summary>
    public static GlAccountNumber Of(string text) =>
        TryOf(text, out var number) ? number : throw new ArgumentException($"A GL account number is 1 to {Longest} capital letters, digits and hyphens.", nameof(text));

    public override string ToString() => Value;
}
