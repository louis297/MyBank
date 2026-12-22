using System.Diagnostics.CodeAnalysis;

namespace MyBank.Payments.Domain;

/// <summary>
/// Why an outward payment comes back (CH5 R5): a code of ISO 20022's external code set for return reasons, and one of those
/// that the bank gives. The list is held here, once.
/// </summary>
public sealed record ReturnReason
{
    /// <summary>The codes, in the order of the table "The return reasons" of CH5.</summary>
    public static IReadOnlyList<string> Codes { get; } = ["AC01", "AC04", "AC06", "AG01", "MD07", "MS03"];

    private ReturnReason(string code) => Code = code;

    public string Code { get; }

    public static ReturnReason Of(string? code) =>
        TryOf(code, out var reason) ? reason : throw new ArgumentException($"A return reason is one of {string.Join(", ", Codes)}.", nameof(code));

    public static bool TryOf(string? code, [NotNullWhen(true)] out ReturnReason? reason)
    {
        reason = code is not null && Codes.Contains(code, StringComparer.Ordinal) ? new ReturnReason(code) : null;
        return reason is not null;
    }

    public override string ToString() => Code;
}
