using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Platform;

namespace MyBank.Core.Interest.Tax;

/// <summary>The tax data of a customer, as the read gives it (PE4 R14).</summary>
/// <param name="Customer">Its customer number.</param>
/// <param name="Kind">What it is.</param>
/// <param name="TaxRule">The word of the tax rule of the core.</param>
/// <param name="Records">Every tax data record of the customer, in the order of the numbers, each with how long it holds.</param>
/// <param name="HoldsNow">The number of the record that holds on the business date, or null when none does, and in a core with no business date.</param>
/// <param name="Now">What an interest payment of the business date would be taxed by, or null in a core with no business date.</param>
public sealed record TaxDataOfACustomer(
    CustomerNumber Customer, CustomerKind Kind, string TaxRule, IReadOnlyList<(CustomerTaxData Record, TaxDataSpan Span)> Records, TaxDataNumber? HoldsNow, TaxTreatment? Now);

/// <summary>
/// The read of the tax data of one customer (PE4 R14). It takes no lock and changes nothing, and is answered whatever the state of the business date. A customer
/// has few records, so it has no pages.
/// </summary>
public sealed class TaxDataReading(ModuleContexts<InterestDbContext> contexts, CustomersReading customers, BusinessDateReading dates, ITaxRule rule)
{
    /// <summary>The tax data of the customer, or null when no customer has the number.</summary>
    public async Task<TaxDataOfACustomer?> Read(CustomerNumber customer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(customer);
        if ((await customers.Read([customer], cancellationToken)).SingleOrDefault() is not { } its)
        {
            return null;
        }

        var today = (await dates.Picture(cancellationToken)).Current?.Date;
        await using var context = contexts.Create();
        var rows = await context.CustomerTaxData.AsNoTracking().Where(row => row.CustomerNumber == customer.Value).OrderBy(row => row.TaxDataNumber).ToListAsync(cancellationToken);
        var records = rows.ConvertAll(row => row.TaxDataRecord());
        var spans = TaxDataCalendar.Spans(rows.Starts());
        var holds = today is { } date ? TaxDataCalendar.HoldingOn(rows.Starts(), date) : null;
        return new TaxDataOfACustomer(
            customer,
            its.Kind,
            rule.Word,
            records.ConvertAll(record => (record, spans[record.Number])),
            holds,
            today is { } now ? rule.Treat(its.Kind, records.SingleOrDefault(record => record.Number == holds)?.TaxData, now) : null);
    }
}
