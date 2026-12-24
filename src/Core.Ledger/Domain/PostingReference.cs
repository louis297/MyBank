using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The reference that a caller gives a posting (ADR 0008 points 14 and 15, CL3 R11). It is unique among all postings, for good, and is
/// matched exactly. Each kind of caller makes its references in a form of its own, inside this one.
/// </summary>
public sealed record PostingReference
{
    private const int Longest = 35;

    private PostingReference(string value) => Value = value;

    public string Value { get; }

    /// <summary>The reference of the text: 1 to 35 characters, each a letter of ASCII, a digit or a hyphen. False when it is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out PostingReference? reference)
    {
        reference = text is { Length: >= 1 and <= Longest } && text.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-')
            ? new PostingReference(text)
            : null;
        return reference is not null;
    }

    /// <summary>The reference of the text. Throws when it is none.</summary>
    public static PostingReference Of(string text) =>
        TryOf(text, out var reference) ? reference : throw new ArgumentException($"A posting reference is 1 to {Longest} letters, digits and hyphens.", nameof(text));

    public override string ToString() => Value;
}
