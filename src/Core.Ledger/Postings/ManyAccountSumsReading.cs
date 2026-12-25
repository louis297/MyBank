using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Postings;

/// <summary>An account whose lines are to be added up, and the currency in which it is kept.</summary>
public sealed record KeptAccount(AccountId Account, Currency Currency);

/// <summary>
/// The read of the sums of many accounts by value date, as the books stand (PE6 R5, ADR 0001 point 20). It takes no lock and changes nothing, and does not ask
/// whether an account exists. The ledger keeps no figure for it: each answer is added up from the posting lines.
/// </summary>
public sealed class ManyAccountSumsReading(ModuleContexts<LedgerDbContext> contexts)
{
    /// <summary>The largest number of accounts of one read.</summary>
    public const int MostAccounts = 1_000;

    /// <summary>For each of the accounts, its sums up to the value date and those of each later value date.</summary>
    /// <param name="accounts">From 1 to <see cref="MostAccounts"/> accounts, in ascending order of their ids. A line of one in another currency than the one given is a fault.</param>
    /// <param name="upTo">The value date.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<AccountSumsByValueDate>> Read(IReadOnlyList<KeptAccount> accounts, BusinessDate upTo, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await Read(context, accounts, upTo, cancellationToken);
    }

    /// <summary>The same, read in the module transaction of the caller.</summary>
    /// <param name="transaction">The transaction, whose own writes it sees.</param>
    /// <param name="accounts">From 1 to <see cref="MostAccounts"/> accounts, in ascending order of their ids. A line of one in another currency than the one given is a fault.</param>
    /// <param name="upTo">The value date.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<AccountSumsByValueDate>> Read(
        ModuleTransaction transaction, IReadOnlyList<KeptAccount> accounts, BusinessDate upTo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        await using var context = transaction.LedgerContext();
        return await Read(context, accounts, upTo, cancellationToken);
    }

    private static Task<IReadOnlyList<AccountSumsByValueDate>> Read(LedgerDbContext context, IReadOnlyList<KeptAccount> accounts, BusinessDate upTo, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
