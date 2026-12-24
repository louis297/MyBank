using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.BusinessDates;

/// <summary>The rows of the business date (CL1 R8): the latest date of the history, with the first business date record.</summary>
internal sealed record CurrentRows(FirstBusinessDateRecord First, BusinessDate Date, DateTimeOffset OpenedAt, DateTimeOffset? ClosingSince)
{
    /// <summary>Closing when the history says so, and open otherwise.</summary>
    public BusinessDateState State => ClosingSince is null ? BusinessDateState.Open : BusinessDateState.Closing;

    /// <summary>Reads them, or null when the core has no business date. No system time decides which rows are the latest.</summary>
    public static async Task<CurrentRows?> Read(LedgerDbContext context, CancellationToken cancellationToken)
    {
        if (await context.FirstBusinessDates.AsNoTracking().SingleOrDefaultAsync(cancellationToken) is not { } first)
        {
            return null;
        }

        // One statement, so that the rows are of one moment. The business date has an open row, and perhaps a closing row.
        var latest = await context.BusinessDateChanges.AsNoTracking().OrderByDescending(row => row.BusinessDate).Take(2).ToListAsync(cancellationToken);
        var date = latest[0].BusinessDate;
        DateTimeOffset? At(BusinessDateState state) => latest.SingleOrDefault(row => row.BusinessDate == date && row.State == state)?.ChangedAt;
        return new CurrentRows(
            first,
            date,
            At(BusinessDateState.Open) ?? throw new InvalidOperationException($"The history of the business date has no row that opened {date}."),
            At(BusinessDateState.Closing));
    }
}
