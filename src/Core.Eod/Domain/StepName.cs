using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Eod.Domain;

/// <summary>
/// The name of a step of EOD (PE3 R10): 1 to 35 letters, the first of them small. It never changes once a run has recorded it, and is never
/// given to other work.
/// </summary>
public sealed record StepName
{
    private const int Longest = 35;

    private StepName(string value) => Value = value;

    public string Value { get; }

    /// <summary>The name, or false when the text is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out StepName? name)
    {
        name = text is { Length: >= 1 and <= Longest } && char.IsAsciiLetterLower(text[0]) && text.All(char.IsAsciiLetter) ? new StepName(text) : null;
        return name is not null;
    }

    /// <summary>The name. Throws when the text is none.</summary>
    public static StepName Of(string text) =>
        TryOf(text, out var name) ? name : throw new ArgumentException($"A step name is 1 to {Longest} letters, the first of them small.", nameof(text));

    public override string ToString() => Value;
}
