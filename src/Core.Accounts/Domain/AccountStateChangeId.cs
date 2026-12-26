using System.Globalization;

namespace MyBank.Core.Accounts.Domain;

/// <summary>The id that the core gives a change of state (CL5 R16). It may have gaps. Among the changes of one account it rises in the order in which they were made.</summary>
public sealed record AccountStateChangeId
{
    private AccountStateChangeId(long value) => Value = value;

    public long Value { get; }

    /// <summary>The id, a whole number from 1. Throws when the number is none.</summary>
    public static AccountStateChangeId Of(long value) =>
        value >= 1 ? new AccountStateChangeId(value) : throw new ArgumentOutOfRangeException(nameof(value), value, "The id of a change of state is 1 or above.");

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
