using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Ledger.Domain;

/// <summary>The text for a person that a posting may carry (ADR 0008 point 8, CL3 R11), kept as it was given. Nothing decides by it.</summary>
public sealed record Narrative
{
    public const int Longest = 140;

    private Narrative(string value) => Value = value;

    public string Value { get; }

    /// <summary>The narrative, of 1 to 140 characters and none a control character, or false when the text is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out Narrative? narrative)
    {
        narrative = LedgerText.IsText(text, Longest) ? new Narrative(text!) : null;
        return narrative is not null;
    }

    /// <summary>The narrative. Throws when the text is none.</summary>
    public static Narrative Of(string text) =>
        TryOf(text, out var narrative) ? narrative : throw new ArgumentException($"A narrative is 1 to {Longest} characters, none a control character.", nameof(text));

    public override string ToString() => Value;
}
