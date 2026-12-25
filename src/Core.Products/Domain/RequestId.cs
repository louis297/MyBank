using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Products.Domain;

/// <summary>
/// The id that who asks makes up for a change of rates (PE1 R12): 1 to 35 characters, each a letter, a digit or a hyphen, matched exactly.
/// The same request sent again under it is harmless.
/// </summary>
public sealed record RequestId
{
    private const int Longest = 35;

    private RequestId(string value) => Value = value;

    public string Value { get; }

    /// <summary>The id, or false when the text is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out RequestId? id)
    {
        id = text is { Length: >= 1 and <= Longest } && text.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-') ? new RequestId(text) : null;
        return id is not null;
    }

    /// <summary>The id. Throws when the text is none.</summary>
    public static RequestId Of(string text) =>
        TryOf(text, out var id) ? id : throw new ArgumentException($"A request id is 1 to {Longest} letters, digits and hyphens.", nameof(text));

    public override string ToString() => Value;
}
