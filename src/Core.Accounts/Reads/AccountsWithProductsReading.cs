using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>An account, as the work that goes over many accounts reads it (PE1 R18, PE2 R10, PE6 R7, PE4 R5, PE5 R14).</summary>
/// <param name="Id">The id by which the ledger knows it.</param>
/// <param name="Number">Its account number.</param>
/// <param name="Customer">The number of its customer.</param>
/// <param name="CustomerKind">The kind of its customer.</param>
/// <param name="Product">The product that it runs under, or null for one that was opened before there were products. What the code means is for Core.Products to say.</param>
/// <param name="Currency">Its currency.</param>
/// <param name="OpenedOn">The business date on which it was opened.</param>
/// <param name="State">Its state.</param>
/// <param name="Kept">Its kept balance, of the same moment as its state.</param>
/// <param name="UnusedSince">The business date since which it is unused, of the same moment.</param>
public sealed record AccountWithProduct(
    AccountId Id,
    AccountNumber Number,
    CustomerNumber Customer,
    CustomerKind CustomerKind,
    ProductCode? Product,
    Currency Currency,
    BusinessDate OpenedOn,
    AccountState State,
    Money Kept,
    BusinessDate UnusedSince);

/// <summary>
/// The reads of the accounts with their customers, their products, their states, their kept balances and the dates since which they are unused: of every account, in pages (PE1 R18, PE2 R10), and of a list (PE6 R7).
/// They take no lock and change nothing, and are answered whatever the state of the business date.
/// </summary>
public sealed class AccountsWithProductsReading(ModuleContexts<AccountsDbContext> contexts)
{
    /// <summary>The largest size of a page, and of a list.</summary>
    public const int LargestPage = 1_000;

    /// <summary>The accounts after an account id, in the ascending order of their ids. Fewer than the size means that there are no more.</summary>
    /// <param name="after">The account id to read after, or null to read from the first.</param>
    /// <param name="size">How many are given at most, from 1 to <see cref="LargestPage"/>.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<AccountWithProduct>> Read(AccountId? after, int size, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await Read(context, after, size, cancellationToken);
    }

    /// <summary>The same, read in the module transaction of the caller.</summary>
    /// <param name="transaction">The transaction, whose own writes it sees.</param>
    /// <param name="after">The account id to read after, or null to read from the first.</param>
    /// <param name="size">How many are given at most, from 1 to <see cref="LargestPage"/>.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<AccountWithProduct>> Read(ModuleTransaction transaction, AccountId? after, int size, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        await using var context = transaction.AccountsContext();
        return await Read(context, after, size, cancellationToken);
    }

    /// <summary>The accounts that have one of these ids, in the ascending order of the ids. An id that no account has gives nothing.</summary>
    /// <param name="accounts">From 1 to <see cref="LargestPage"/> account ids.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<AccountWithProduct>> Read(IReadOnlyCollection<AccountId> accounts, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await Read(context, accounts, cancellationToken);
    }

    /// <summary>The same, read in the module transaction of the caller.</summary>
    /// <param name="transaction">The transaction, whose own writes it sees.</param>
    /// <param name="accounts">From 1 to <see cref="LargestPage"/> account ids.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<AccountWithProduct>> Read(ModuleTransaction transaction, IReadOnlyCollection<AccountId> accounts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        await using var context = transaction.AccountsContext();
        return await Read(context, accounts, cancellationToken);
    }

    private static async Task<IReadOnlyList<AccountWithProduct>> Read(AccountsDbContext context, IReadOnlyCollection<AccountId> accounts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        if (accounts.Count is < 1 or > LargestPage)
        {
            throw new ArgumentException($"A list has 1 to {LargestPage} accounts, not {accounts.Count}.", nameof(accounts));
        }

        var ids = accounts.Select(its => its.Value).ToList();
        return await WithBalances(context, context.Accounts.AsNoTracking().Where(row => ids.Contains(row.AccountId)), cancellationToken);
    }

    private static async Task<IReadOnlyList<AccountWithProduct>> Read(AccountsDbContext context, AccountId? after, int size, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, LargestPage);
        var above = after?.Value ?? 0;
        return await WithBalances(context, context.Accounts.AsNoTracking().Where(row => row.AccountId > above).OrderBy(row => row.AccountId).Take(size), cancellationToken);
    }

    /// <summary>These accounts, in the order of their ids. It is one statement, so that the state and the balance of an account are of one moment. A foreign key gives each its customer.</summary>
    internal static async Task<IReadOnlyList<AccountWithProduct>> WithBalances(AccountsDbContext context, IQueryable<AccountRecord> accounts, CancellationToken cancellationToken)
    {
        var rows = await accounts
            .Join(context.Customers.AsNoTracking(), account => account.CustomerNumber, customer => customer.CustomerNumber, (account, customer) => new { Account = account, customer.CustomerKind })
            .LeftJoin(
                context.AccountBalances.AsNoTracking(), its => its.Account.AccountId, balance => balance.AccountId, (its, balance) => new { its.Account, its.CustomerKind, Balance = balance })
            .OrderBy(row => row.Account.AccountId)
            .ToListAsync(cancellationToken);
        return rows.ConvertAll(row =>
        {
            // The steps of EOD read accounts here. The exception of one that fails is logged, and may name an account by its id alone (PE3 R24).
            var balance = row.Balance ?? throw new InvalidOperationException($"The account with the id {row.Account.AccountId} has no balance row.");
            return new AccountWithProduct(
                AccountId.Of(row.Account.AccountId), AccountNumber.Of(row.Account.AccountNumber), CustomerNumber.Of(row.Account.CustomerNumber), row.CustomerKind, row.Account.Product(),
                row.Account.Currency, row.Account.OpenedOn, balance.AccountState, balance.KeptBalance, balance.UnusedSince);
        });
    }
}
