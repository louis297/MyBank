using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>
/// What a customer gives the bank so that the tax office knows whose interest it was (PE4 R8): to every part of the core but the tax rule, a text of 1 to 20
/// characters, each a capital letter or a digit, matched exactly. Only a tax rule says which texts are one. It is personal data, so it does not write itself:
/// whoever may show it asks for its <see cref="Value"/>.
/// </summary>
public sealed record TaxNumber
{
    private const int Longest = 20;

    private TaxNumber(string value) => Value = value;

    public string Value { get; }

    /// <summary>The number, or false when the text has not the form of any.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out TaxNumber? number)
    {
        number = text is { Length: >= 1 and <= Longest } && text.All(letter => char.IsAsciiLetterUpper(letter) || char.IsAsciiDigit(letter)) ? new TaxNumber(text) : null;
        return number is not null;
    }

    /// <summary>The number. Throws when the text has not the form of any, and does not write the text.</summary>
    public static TaxNumber Of(string text) =>
        TryOf(text, out var number) ? number : throw new ArgumentException($"A tax number is 1 to {Longest} capital letters and digits.", nameof(text));

    public override string ToString() => "(a tax number)";
}
