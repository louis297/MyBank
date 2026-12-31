using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>A customer (CL2 R5 and R8). The request id of its opening is told to nobody.</summary>
/// <param name="Number">Its customer number.</param>
/// <param name="Content">Its kind and its name.</param>
/// <param name="OpenedOn">The business date on which it was opened.</param>
/// <param name="OpenedBy">The name of who opened it.</param>
/// <param name="OpenedAt">The system time at which it was opened.</param>
/// <param name="TakenOnBatch">The batch that brought it, or null for one that the core opened (MG3 R29).</param>
/// <param name="Accounts">Its accounts, in the order of their account ids.</param>
public sealed record Customer(
    CustomerNumber Number,
    CustomerContent Content,
    BusinessDate OpenedOn,
    string OpenedBy,
    DateTimeOffset OpenedAt,
    BatchNumber? TakenOnBatch,
    IReadOnlyList<AccountOfCustomer> Accounts);

/// <summary>An account, as the read of its customer lists it (CL2 R8, PE1 R18).</summary>
/// <param name="Number">Its account number.</param>
/// <param name="Product">The product that it runs under, or null for one that was opened before there were products.</param>
/// <param name="Currency">Its currency.</param>
/// <param name="OpenedOn">The business date on which it was opened.</param>
public sealed record AccountOfCustomer(AccountNumber Number, ProductCode? Product, Currency Currency, BusinessDate OpenedOn);

/// <summary>The read of a customer (CL2 R8). It takes no lock and changes nothing, and is answered whatever the state of the business date.</summary>
public sealed class CustomerReading(ModuleContexts<AccountsDbContext> contexts)
{
    /// <summary>The customer, or null when none has the number.</summary>
    public async Task<Customer?> Read(CustomerNumber number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(number);
        await using var context = contexts.Create();
        if (await context.Customers.AsNoTracking().SingleOrDefaultAsync(row => row.CustomerNumber == number.Value, cancellationToken) is not { } customer)
        {
            return null;
        }

        // Nothing of the customer has changed since, and its take-on record was written with it, so the statements give one picture.
        var takenOn = await context.CustomersTakenOn.AsNoTracking().SingleOrDefaultAsync(row => row.CustomerNumber == number.Value, cancellationToken);
        var accounts = await context.Accounts.AsNoTracking()
            .Where(row => row.CustomerNumber == number.Value)
            .OrderBy(row => row.AccountId)
            .ToListAsync(cancellationToken);
        return new Customer(
            number,
            customer.Content(),
            customer.OpenedOn,
            customer.OpenedBy,
            customer.OpenedAt,
            takenOn is null ? null : BatchNumber.Of(takenOn.BatchNumber),
            accounts.ConvertAll(row => new AccountOfCustomer(AccountNumber.Of(row.AccountNumber), row.Product(), row.Currency, row.OpenedOn)));
    }
}
