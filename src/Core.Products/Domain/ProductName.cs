using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Products.Domain;

/// <summary>The name of a product (PE1 R6), kept as it was given. Nothing decides by it.</summary>
public sealed record ProductName
{
    public const int Longest = 70;

    private ProductName(string value) => Value = value;

    public string Value { get; }

    /// <summary>The name, of 1 to 70 characters and none a control character, or false when the text is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out ProductName? name)
    {
        name = ProductsText.IsText(text, Longest) ? new ProductName(text!) : null;
        return name is not null;
    }

    /// <summary>The name. Throws when the text is none.</summary>
    public static ProductName Of(string text) =>
        TryOf(text, out var name) ? name : throw new ArgumentException($"The name of a product is 1 to {Longest} characters, none a control character.", nameof(text));

    public override string ToString() => Value;
}
