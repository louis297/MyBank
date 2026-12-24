using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// The number by which an account is named outside the tables of the core (CL2 R9): 1 to 34 characters, each a capital letter of ASCII, a
/// digit or a hyphen, matched exactly. Whether such a text is an account number of the bank is for an account number rule to say, and
/// a use case takes one only from the rule. No other code reads anything from it.
/// </summary>
public sealed record AccountNumber
{
    private const int Longest = 34;

    private AccountNumber(string value) => Value = value;

    public string Value { get; }

    /// <summary>The number of the text, or false when the text is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out AccountNumber? number)
    {
        number = text is { Length: >= 1 and <= Longest } && text.All(letter => char.IsAsciiLetterUpper(letter) || char.IsAsciiDigit(letter) || letter == '-')
            ? new AccountNumber(text)
            : null;
        return number is not null;
    }

    /// <summary>The number of the text. Throws when it is none.</summary>
    public static AccountNumber Of(string text) =>
        TryOf(text, out var number) ? number : throw new ArgumentException($"An account number is 1 to {Longest} capital letters, digits and hyphens.", nameof(text));

    public override string ToString() => Value;
}
