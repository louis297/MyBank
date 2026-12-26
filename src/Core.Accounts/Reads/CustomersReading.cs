using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Reads;

/// <summary>A customer, as the read of a list gives it (PE4 R5).</summary>
/// <param name="Number">Its customer number.</param>
/// <param name="Kind">Its kind.</param>
/// <param name="Name">Its name.</param>
public sealed record CustomerOfAList(CustomerNumber Number, CustomerKind Kind, CustomerName Name);

/// <summary>The read of the customers of a list (PE4 R5). It takes no lock and changes nothing, and is answered whatever the state of the business date.</summary>
public sealed class CustomersReading(ModuleContexts<AccountsDbContext> contexts)
{
    /// <summary>The largest size of a list.</summary>
    public const int LargestList = 1_000;

    /// <summary>The customers that have one of these numbers, in the ascending order of the numbers. A number that no customer has gives nothing.</summary>
    /// <param name="customers">From 1 to <see cref="LargestList"/> customer numbers.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<CustomerOfAList>> Read(IReadOnlyCollection<CustomerNumber> customers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(customers);
        if (customers.Count is < 1 or > LargestList)
        {
            throw new ArgumentException($"A list has 1 to {LargestList} customers, not {customers.Count}.", nameof(customers));
        }

        var numbers = customers.Select(its => its.Value).ToList();
        await using var context = contexts.Create();
        var rows = await context.Customers.AsNoTracking().Where(row => numbers.Contains(row.CustomerNumber)).OrderBy(row => row.CustomerNumber).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new CustomerOfAList(CustomerNumber.Of(row.CustomerNumber), row.CustomerKind, CustomerName.Of(row.Name)));
    }
}
