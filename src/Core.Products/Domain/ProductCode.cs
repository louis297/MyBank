using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Products.Domain;

/// <summary>
/// The code by which a product is named (PE1 R6). The operator who opens the product gives it, it is matched exactly, and no code reads
/// anything from it: not a currency, and not whether the product pays interest.
/// </summary>
public sealed record ProductCode
{
    private const int Longest = 20;

    private ProductCode(string value) => Value = value;

    public string Value { get; }

    /// <summary>The code of the text: 1 to 20 characters, each a capital letter of ASCII, a digit or a hyphen. False when it is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out ProductCode? code)
    {
        code = text is { Length: >= 1 and <= Longest } && text.All(letter => char.IsAsciiLetterUpper(letter) || char.IsAsciiDigit(letter) || letter == '-')
            ? new ProductCode(text)
            : null;
        return code is not null;
    }

    /// <summary>The code of the text. Throws when it is none.</summary>
    public static ProductCode Of(string text) =>
        TryOf(text, out var code) ? code : throw new ArgumentException($"A product code is 1 to {Longest} capital letters, digits and hyphens.", nameof(text));

    public override string ToString() => Value;
}
