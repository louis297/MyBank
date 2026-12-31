using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>An account that a batch brought, as it is now (MG5 R23).</summary>
/// <param name="Id">The id by which the ledger knows it.</param>
/// <param name="Number">Its account number.</param>
/// <param name="Customer">Its customer.</param>
/// <param name="Product">The product that it runs under.</param>
/// <param name="Currency">Its currency.</param>
/// <param name="OpenedOn">Its opening date, which is the business date on which it was taken on.</param>
/// <param name="TakenOn">Its take-on record.</param>
/// <param name="Balance">Its kept balance, its amount on hold, its state and the date since which it is unused.</param>
/// <param name="Holds">Its holds in place, in the order in which they were placed.</param>
/// <param name="Freeze">Its account freeze in place, or null.</param>
public sealed record AccountOfABatch(
    AccountId Id,
    AccountNumber Number,
    CustomerNumber Customer,
    ProductCode? Product,
    Currency Currency,
    BusinessDate OpenedOn,
    AccountTakeOn TakenOn,
    AccountBalance Balance,
    IReadOnlyList<HoldInPlace> Holds,
    AccountFreeze? Freeze);

/// <summary>
/// The read of the accounts that a batch took on (MG5 R23), in pages. It takes no lock and changes nothing, and is answered whatever the state of the business
/// date. An account, its balance and its holds are of one moment.
/// </summary>
public sealed class AccountsOfABatchReading(ModuleTransactions transactions)
{
    /// <summary>The largest size of a page.</summary>
    public const int LargestPage = 1_000;

    /// <summary>The accounts of the batch after an account id, in the order of the ids. Fewer than the size means that there are no more.</summary>
    /// <param name="batch">The batch number.</param>
    /// <param name="after">The account id to read after, or null for the first page.</param>
    /// <param name="size">How many are given at most, from 1 to <see cref="LargestPage"/>.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<IReadOnlyList<AccountOfABatch>> Read(BatchNumber batch, AccountId? after, int size, CancellationToken cancellationToken) =>
        transactions.Picture((picture, token) => Read(picture, batch, after, size, token), cancellationToken);

    /// <summary>The same, in a picture that the caller made.</summary>
    public Task<IReadOnlyList<AccountOfABatch>> Read(ModuleTransaction picture, BatchNumber batch, AccountId? after, int size, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
