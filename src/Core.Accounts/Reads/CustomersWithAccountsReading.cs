using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Reads;

/// <summary>A customer with its accounts (PE7 R1).</summary>
/// <param name="Number">Its customer number.</param>
/// <param name="Kind">Its kind.</param>
/// <param name="Name">Its name.</param>
/// <param name="Accounts">Every account of it, also one that is closed, in the ascending order of their ids.</param>
public sealed record CustomerWithAccounts(CustomerNumber Number, CustomerKind Kind, CustomerName Name, IReadOnlyList<AccountWithProduct> Accounts);

/// <summary>
/// The reads of the customers with their accounts (PE7 R1): of one, and of the customers after a customer number, in pages. The caller gives its picture, so
/// that the customers, their accounts and the balances are of one moment. They take no lock and change nothing, and are answered whatever the state of the
/// business date.
/// </summary>
public sealed class CustomersWithAccountsReading
{
    /// <summary>The largest size of a page.</summary>
    public const int LargestPage = 100;

    /// <summary>The customer with its accounts, or null when none has the number.</summary>
    /// <param name="picture">The picture of the caller.</param>
    /// <param name="customer">The customer number.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<CustomerWithAccounts?> Read(ModuleTransaction picture, CustomerNumber customer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(customer);
        await using var context = picture.AccountsContext();
        return (await WithAccounts(context, context.Customers.AsNoTracking().Where(row => row.CustomerNumber == customer.Value), cancellationToken)).SingleOrDefault();
    }

    /// <summary>The customers after a customer number, in the ascending order of the numbers. Fewer than the size means that there are no more.</summary>
    /// <param name="picture">The picture of the caller.</param>
    /// <param name="after">The customer number to read after. No customer has to have it.</param>
    /// <param name="size">How many are given at most, from 1 to <see cref="LargestPage"/>.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<CustomerWithAccounts>> Read(ModuleTransaction picture, CustomerNumber after, int size, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, LargestPage);
        await using var context = picture.AccountsContext();
        return await WithAccounts(
            context,
            context.Customers.AsNoTracking().Where(row => string.Compare(row.CustomerNumber, after.Value) > 0).OrderBy(row => row.CustomerNumber).Take(size),
            cancellationToken);
    }

    /// <summary>These customers, in the order of their numbers, each with its accounts. The accounts are read by a second statement, which the picture makes one with the first.</summary>
    private static async Task<IReadOnlyList<CustomerWithAccounts>> WithAccounts(AccountsDbContext context, IQueryable<CustomerRecord> customers, CancellationToken cancellationToken)
    {
        var rows = await customers.OrderBy(row => row.CustomerNumber).ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return [];
        }

        var numbers = rows.ConvertAll(row => row.CustomerNumber);
        var accounts = (await AccountsWithProductsReading.WithBalances(
            context, context.Accounts.AsNoTracking().Where(row => numbers.Contains(row.CustomerNumber)), cancellationToken)).ToLookup(account => account.Customer);
        return rows.ConvertAll(row =>
        {
            var number = CustomerNumber.Of(row.CustomerNumber);
            return new CustomerWithAccounts(number, row.CustomerKind, CustomerName.Of(row.Name), [.. accounts[number]]);
        });
    }
}
