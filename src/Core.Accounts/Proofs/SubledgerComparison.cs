using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Proofs;

/// <summary>What the balance row of an account says, and what its records say (CL6 R8, PE5 R8). Each amount is in the currency of the account.</summary>
/// <param name="KeptBalance">The kept balance, by the balance row.</param>
/// <param name="LinesBalance">The credits less the debits of its lines.</param>
/// <param name="AmountOnHold">The amount on hold, by the balance row.</param>
/// <param name="HoldsInPlace">The sum of the money of its holds in place.</param>
/// <param name="UnusedSince">The date since which it is unused, by the balance row.</param>
/// <param name="RecordsUnusedSince">The same by its records: the latest of its opening, its last movement and its last change to open.</param>
public sealed record ComparedFigures(
    Money KeptBalance, Money LinesBalance, Money AmountOnHold, Money HoldsInPlace, BusinessDate UnusedSince, BusinessDate RecordsUnusedSince);

/// <summary>An account that differs from its records, or an account id that lines name and no account has (CL6 R8).</summary>
/// <param name="Id">The account id.</param>
/// <param name="Number">The account number, or null when no account has the id.</param>
/// <param name="GlAccount">The GL account that the account stands under. For an id that no account has, the one of its lines, the first by number when there are more.</param>
/// <param name="Differences">By what it differs, in their order. Never empty.</param>
/// <param name="Figures">What was compared, or null when there is no account or no balance row.</param>
public sealed record DifferingAccount(
    AccountId Id, AccountNumber? Number, GlAccountNumber GlAccount, IReadOnlyList<AccountDifference> Differences, ComparedFigures? Figures);

/// <summary>The comparison of the subledger with the GL (CL6 R7 and R8, ADR 0008 point 40), of the books at one moment.</summary>
/// <param name="GlAccounts">Each GL account that has a subledger, in the order of the GL account numbers.</param>
/// <param name="Accounts">The accounts that differ, in the order of their account ids, <see cref="AtMost"/> at most.</param>
/// <param name="DifferingAccounts">The number of all the accounts that differ.</param>
public sealed record SubledgerComparison(IReadOnlyList<GlAccountComparison> GlAccounts, IReadOnlyList<DifferingAccount> Accounts, int DifferingAccounts)
{
    /// <summary>How many of the accounts that differ are given at most.</summary>
    public const int AtMost = 100;

    /// <summary>Whether every GL account agrees and no account differs.</summary>
    public bool Agrees => DifferingAccounts == 0 && GlAccounts.All(account => account.Agrees);
}
