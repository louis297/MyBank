using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// The text for a person that says why an operator asked for a hold, an account freeze or a change of state, or for the end of one (CL5),
/// kept as it was given. Nothing decides by it, and no log entry holds one. It is not the reason of a refusal, which is a word.
/// </summary>
public sealed record StatedReason
{
    public const int Longest = 140;

    private StatedReason(string value) => Value = value;

    public string Value { get; }

    /// <summary>The stated reason, of 1 to 140 characters and none a control character, or false when the text is none.</summary>
    public static bool TryOf(string? text, [NotNullWhen(true)] out StatedReason? reason)
    {
        reason = AccountsText.IsText(text, Longest) ? new StatedReason(text!) : null;
        return reason is not null;
    }

    /// <summary>The stated reason. Throws when the text is none.</summary>
    public static StatedReason Of(string text) =>
        TryOf(text, out var reason) ? reason : throw new ArgumentException($"A stated reason is 1 to {Longest} characters, none a control character.", nameof(text));

    public override string ToString() => Value;
}
