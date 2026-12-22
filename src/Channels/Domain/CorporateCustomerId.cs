using System.Diagnostics.CodeAnalysis;

namespace MyBank.Channels.Domain;

/// <summary>
/// The id of a corporate customer (CH3 R7): 1 to 35 characters, each a small letter a to z, a digit or a hyphen. An
/// operator gives it, it is matched exactly, and it never changes.
/// </summary>
public sealed record CorporateCustomerId
{
    public const int MaxLength = 35;

    private CorporateCustomerId(string text) => Text = text;

    public string Text { get; }

    public static bool TryOf(string? text, [NotNullWhen(true)] out CorporateCustomerId? id)
    {
        id = text is { Length: >= 1 and <= MaxLength } && text.All(IsAllowed) ? new CorporateCustomerId(text) : null;
        return id is not null;
    }

    private static bool IsAllowed(char character) => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-';

    public override string ToString() => Text;
}
