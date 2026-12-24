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
    public static AccountSums Of(Money debits, Money credits)
    {
        ArgumentNullException.ThrowIfNull(debits);
        ArgumentNullException.ThrowIfNull(credits);
        if (debits.Currency != credits.Currency)
        {
            throw new ArgumentException("The two sums of an account are in one currency.", nameof(credits));
        }

        return new AccountSums(NotBelowZero(debits, nameof(debits)), NotBelowZero(credits, nameof(credits)));
    }

    private static Money NotBelowZero(Money sum, string name) =>
        sum >= Money.Zero(sum.Currency) ? sum : throw new ArgumentException("A sum of lines is not below zero.", name);
}
