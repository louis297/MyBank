using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Ledger.Domain;

/// <summary>The name of a GL account (CL3 R8), kept as it was given. Nothing decides by it.</summary>
public sealed record GlAccountName
{
    public const int Longest = 70;

    private GlAccountName(string value) => Value = value;

    public string Value { get; }

    /// <summary>The name, of 1 to 70 characters and none a control character, or false when the text is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out GlAccountName? name)
    {
        name = LedgerText.IsText(text, Longest) ? new GlAccountName(text!) : null;
        return name is not null;
    }

    /// <summary>The name. Throws when the text is none.</summary>
    public static GlAccountName Of(string text) =>
        TryOf(text, out var name) ? name : throw new ArgumentException($"The name of a GL account is 1 to {Longest} characters, none a control character.", nameof(text));

    public override string ToString() => Value;
}
