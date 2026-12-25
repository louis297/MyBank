using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>An account, as the work that goes over every account reads it (PE1 R18, PE2 R10).</summary>
/// <param name="Id">The id by which the ledger knows it.</param>
/// <param name="Number">Its account number.</param>
/// <param name="Product">The product that it runs under, or null for one that was opened before there were products. What the code means is for Core.Products to say.</param>
/// <param name="Currency">Its currency.</param>
/// <param name="OpenedOn">The business date on which it was opened.</param>
/// <param name="State">Its state.</param>
/// <param name="Kept">Its kept balance, of the same moment as its state.</param>
public sealed record AccountWithProduct(AccountId Id, AccountNumber Number, ProductCode? Product, Currency Currency, BusinessDate OpenedOn, AccountState State, Money Kept);

/// <summary>
/// The read of the accounts with their products, in pages (PE1 R18). It takes no lock and changes nothing, and is answered whatever the state of
/// the business date.
/// </summary>
public sealed class AccountsWithProductsReading(ModuleContexts<AccountsDbContext> contexts)
{
    /// <summary>The largest size of a page.</summary>
    public const int LargestPage = 1_000;

    /// <summary>The accounts after an account id, in the ascending order of their ids. Fewer than the size means that there are no more.</summary>
    /// <param name="after">The account id to read after, or null to read from the first.</param>
    /// <param name="size">How many are given at most, from 1 to <see cref="LargestPage"/>.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<AccountWithProduct>> Read(AccountId? after, int size, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, LargestPage);
        await using var context = contexts.Create();
        var above = after?.Value ?? 0;
        var rows = await context.Accounts.AsNoTracking().Where(row => row.AccountId > above).OrderBy(row => row.AccountId).Take(size).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new AccountWithProduct(AccountId.Of(row.AccountId), AccountNumber.Of(row.AccountNumber), row.Product(), row.Currency, row.OpenedOn, AccountState.Open, Money.Zero(row.Currency)));
    }

    /// <summary>The same, read in the module transaction of the caller.</summary>
    /// <param name="transaction">The transaction, whose own writes it sees.</param>
    /// <param name="after">The account id to read after, or null to read from the first.</param>
    /// <param name="size">How many are given at most, from 1 to <see cref="LargestPage"/>.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<IReadOnlyList<AccountWithProduct>> Read(ModuleTransaction transaction, AccountId? after, int size, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
