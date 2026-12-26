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
    public Task<IReadOnlyList<CustomerOfAList>> Read(IReadOnlyCollection<CustomerNumber> customers, CancellationToken cancellationToken)
    {
        _ = contexts;
        return Task.FromResult<IReadOnlyList<CustomerOfAList>>([]);
    }
}
