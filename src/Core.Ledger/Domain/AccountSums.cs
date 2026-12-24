using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The sums of an account up to a value date (CL4 R7), in one currency. What a credit means to the account is not the ledger's to know, so
/// there is no balance here.
/// </summary>
public sealed record AccountSums
{
    private AccountSums(Money debits, Money credits) => (Debits, Credits) = (debits, credits);

    /// <summary>The sum of the debit lines.</summary>
    public Money Debits { get; }

    /// <summary>The sum of the credit lines.</summary>
    public Money Credits { get; }

    /// <summary>Throws when a sum is below zero, and when the two are in two currencies.</summary>
    public static AccountSums Of(Money debits, Money credits) => throw new NotImplementedException();
}
