using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyBank.Core.Accounts.Domain;

/// <summary>The id that the core gives an account freeze (CL5 R13). It may have gaps.</summary>
public sealed record AccountFreezeId
{
    private AccountFreezeId(long value) => Value = value;

    public long Value { get; }

    /// <summary>The id, a whole number from 1. Throws when the number is none.</summary>
    public static AccountFreezeId Of(long value) =>
        value >= 1 ? new AccountFreezeId(value) : throw new ArgumentOutOfRangeException(nameof(value), value, "An account freeze id is 1 or above.");

    /// <summary>The id that is written as digits, with no sign and no zero before it, or false when the text is none.</summary>
    public static bool TryRead(string? text, [NotNullWhen(true)] out AccountFreezeId? id)
    {
        id = AccountsText.TryDigits(text, out var value) && value >= 1 ? new AccountFreezeId(value) : null;
        return id is not null;
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
