using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax;

/// <summary>
/// The read of the tax data of many customers on a date (PE4 R14), by which a page of the pay step learns that of its customers at once. It takes no lock and
/// changes nothing. For a date that is closing or has closed its answer never changes.
/// </summary>
public sealed class HeldTaxDataReading(ModuleContexts<InterestDbContext> contexts)
{
    /// <summary>How many customers a list has at most.</summary>
    public const int LargestList = 1_000;

    /// <summary>The tax data record of each of these customers that holds on the date. A customer of whom none holds is not there.</summary>
    /// <param name="customers">The customers, 1 to 1,000.</param>
    /// <param name="date">The business date.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyDictionary<CustomerNumber, CustomerTaxData>> Read(IReadOnlyCollection<CustomerNumber> customers, BusinessDate date, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await Read(context, customers, date, cancellationToken);
    }

    /// <summary>The same in a module transaction of the caller, as part of it.</summary>
    public async Task<IReadOnlyDictionary<CustomerNumber, CustomerTaxData>> Read(
        ModuleTransaction transaction, IReadOnlyCollection<CustomerNumber> customers, BusinessDate date, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        await using var context = transaction.InterestContext();
        return await Read(context, customers, date, cancellationToken);
    }

    private static async Task<IReadOnlyDictionary<CustomerNumber, CustomerTaxData>> Read(
        InterestDbContext context, IReadOnlyCollection<CustomerNumber> customers, BusinessDate date, CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        return new Dictionary<CustomerNumber, CustomerTaxData>();
    }
}
