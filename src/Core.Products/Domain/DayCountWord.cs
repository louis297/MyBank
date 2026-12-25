using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Products.Domain;

/// <summary>The word by which a product names its day count (PE1 R14), matched exactly.</summary>
public sealed record DayCountWord
{
    private const int Longest = 20;

    private DayCountWord(string value) => Value = value;

    public string Value { get; }

    /// <summary>The word of the text: 1 to 20 characters, each a small letter of ASCII or a digit. False when it is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out DayCountWord? word)
    {
        word = text is { Length: >= 1 and <= Longest } && text.All(letter => char.IsAsciiLetterLower(letter) || char.IsAsciiDigit(letter)) ? new DayCountWord(text) : null;
        return word is not null;
    }

    /// <summary>The word of the text. Throws when it is none.</summary>
    public static DayCountWord Of(string text) =>
        TryOf(text, out var word) ? word : throw new ArgumentException($"The word of a day count is 1 to {Longest} small letters and digits.", nameof(text));

    public override string ToString() => Value;
}
