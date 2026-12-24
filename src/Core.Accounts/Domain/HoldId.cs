using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyBank.Core.Accounts.Domain;

/// <summary>The id that the core gives a hold (CL5 R10). It may have gaps. Among the holds of one account it rises in the order in which they were placed.</summary>
public sealed record HoldId
{
    private HoldId(long value) => Value = value;

    public long Value { get; }

    /// <summary>The id, a whole number from 1. Throws when the number is none.</summary>
    public static HoldId Of(long value) => value >= 1 ? new HoldId(value) : throw new ArgumentOutOfRangeException(nameof(value), value, "A hold id is 1 or above.");

    /// <summary>The id that is written as digits, with no sign and no zero before it, or false when the text is none.</summary>
    public static bool TryRead(string? text, [NotNullWhen(true)] out HoldId? id)
    {
        id = AccountsText.TryDigits(text, out var value) && value >= 1 ? new HoldId(value) : null;
        return id is not null;
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
