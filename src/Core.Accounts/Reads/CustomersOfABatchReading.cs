using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Reads;

/// <summary>A customer that a batch brought (MG5 R22).</summary>
/// <param name="Number">Its customer number.</param>
/// <param name="Kind">Its kind.</param>
/// <param name="Name">Its name.</param>
public sealed record CustomerOfABatch(CustomerNumber Number, CustomerKind Kind, CustomerName Name);

/// <summary>
/// The read of the customers that a batch took on (MG5 R22), in pages. It takes no lock and changes nothing, and is answered whatever the state of the business
/// date. A batch that brought none has none, whether or not it was ever begun.
/// </summary>
public sealed class CustomersOfABatchReading(ModuleTransactions transactions)
{
    /// <summary>The largest size of a page.</summary>
    public const int LargestPage = 1_000;

    /// <summary>The customers of the batch after a customer number, in the ordinal order of the numbers. Fewer than the size means that there are no more.</summary>
    /// <param name="batch">The batch number.</param>
    /// <param name="after">The customer number to read after, or null for the first page.</param>
    /// <param name="size">How many are given at most, from 1 to <see cref="LargestPage"/>.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<IReadOnlyList<CustomerOfABatch>> Read(BatchNumber batch, CustomerNumber? after, int size, CancellationToken cancellationToken) =>
        transactions.Picture((picture, token) => Read(picture, batch, after, size, token), cancellationToken);

    /// <summary>The same, in a picture that the caller made.</summary>
    public async Task<IReadOnlyList<CustomerOfABatch>> Read(ModuleTransaction picture, BatchNumber batch, CustomerNumber? after, int size, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, LargestPage);
        await using var context = picture.AccountsContext();
        var takenOn = context.CustomersTakenOn.AsNoTracking().Where(row => row.BatchNumber == batch.Value);
        if (after is not null)
        {
            takenOn = takenOn.Where(row => string.Compare(row.CustomerNumber, after.Value) > 0);
        }

        var rows = await takenOn.OrderBy(row => row.CustomerNumber).Take(size)
            .Join(context.Customers.AsNoTracking(), its => its.CustomerNumber, customer => customer.CustomerNumber, (its, customer) => customer)
            .OrderBy(row => row.CustomerNumber)
            .ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new CustomerOfABatch(CustomerNumber.Of(row.CustomerNumber), row.CustomerKind, CustomerName.Of(row.Name)));
    }
}
