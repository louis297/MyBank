using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The id by which the ledger knows an account, and by nothing else (ADR 0001 point 18, CL3 R18). Core.Accounts gives each account one.
/// </summary>
public sealed record AccountId
{
    private AccountId(long value) => Value = value;

    public long Value { get; }

    /// <summary>The id, a whole number from 1. False when the number is none.</summary>
    public static bool TryOf(long value, [NotNullWhen(true)] out AccountId? accountId)
    {
        accountId = value >= 1 ? new AccountId(value) : null;
        return accountId is not null;
    }

    /// <summary>The id. Throws when the number is none.</summary>
    public static AccountId Of(long value) =>
        TryOf(value, out var accountId) ? accountId : throw new ArgumentOutOfRangeException(nameof(value), value, "The id of an account is 1 or above.");

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
