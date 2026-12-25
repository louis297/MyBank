using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.BusinessDates;

/// <summary>The picture of the new core's day (CL1 R14).</summary>
/// <param name="Current">The business date, or null when the core has none.</param>
/// <param name="NotTakingBusiness">Why the core is not taking business, or null when it is.</param>
public sealed record BusinessDatePicture(CurrentBusinessDate? Current, NotTakingBusinessReason? NotTakingBusiness)
{
    public bool IsTakingBusiness => NotTakingBusiness is null;
}

/// <summary>The business date of the new core, and what it began with.</summary>
/// <param name="Date">The business date.</param>
/// <param name="State">Open or closing.</param>
/// <param name="OpenedAt">The system time at which it was opened.</param>
/// <param name="ClosingSince">The system time at which its close started, when it is closing.</param>
/// <param name="First">The first business date record.</param>
/// <param name="Calendar">Where it stands against the real calendar. Null in fast-forward.</param>
public sealed record CurrentBusinessDate(
    BusinessDate Date, BusinessDateState State, DateTimeOffset OpenedAt, DateTimeOffset? ClosingSince, FirstBusinessDateSet First, CalendarPosition? Calendar);

/// <summary>What the first business date record holds.</summary>
public sealed record FirstBusinessDateSet(BusinessDate Date, CalendarMode Mode, string SetBy, DateTimeOffset SetAt);

/// <summary>Where a business date stands against the real calendar.</summary>
/// <param name="IsDue">Whether it is due.</param>
/// <param name="DueAt">The instant at which it is or was due.</param>
/// <param name="DaysBehind">The number of days by which it is behind the calendar date.</param>
public sealed record CalendarPosition(bool IsDue, DateTimeOffset DueAt, int DaysBehind);

/// <summary>What the core knows of one business date that it has or has had (CL1 R22).</summary>
/// <param name="Date">The date.</param>
/// <param name="State">Its state.</param>
/// <param name="OpenedAt">The system time at which it was opened.</param>
/// <param name="ClosingSince">The system time at which its close started, when it has.</param>
/// <param name="ClosedAt">The system time at which it was closed, when it is.</param>
/// <param name="CloseRequest">The request to close it, when an operator asked.</param>
public sealed record BusinessDateReport(
    BusinessDate Date, BusinessDateState State, DateTimeOffset OpenedAt, DateTimeOffset? ClosingSince, DateTimeOffset? ClosedAt, CloseRequestReport? CloseRequest);

/// <summary>A close request: who asked and when, and what became of it (CL1 R18).</summary>
public sealed record CloseRequestReport(string RequestedBy, DateTimeOffset RequestedAt, CloseRequestState State, CloseRefusalReason? Reason, DateTimeOffset? EndedAt);

/// <summary>The reads of the business date (CL1 R14 and R22). They take no lock and change nothing.</summary>
public sealed class BusinessDateReading(ModuleContexts<LedgerDbContext> contexts, BankCalendar calendar, TimeProvider time)
{
    public async Task<BusinessDatePicture> Picture(CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        if (await CurrentRows.Read(context, cancellationToken) is not { } current)
        {
            return new BusinessDatePicture(null, TakingBusiness.ReasonNotTo(null, isDue: false));
        }

        var (first, date) = (current.First, current.Date);
        var position = first.CalendarMode == CalendarMode.RealCalendar ? Position(date, time.GetUtcNow()) : null;
        return new BusinessDatePicture(
            new CurrentBusinessDate(
                date, current.State, current.OpenedAt, current.ClosingSince, new FirstBusinessDateSet(first.BusinessDate, first.CalendarMode, first.SetBy, first.SetAt), position),
            TakingBusiness.ReasonNotTo(current.State, position?.IsDue ?? false));
    }

    /// <summary>One business date and its close request, or null when the core neither has the date nor has had it.</summary>
    public async Task<BusinessDateReport?> Read(BusinessDate date, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await Read(context, date, cancellationToken);
    }

    /// <summary>One business date and its close request, as part of a picture.</summary>
    /// <param name="picture">The module transaction of the picture (CL7 R1).</param>
    /// <param name="date">The business date.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<BusinessDateReport?> Read(ModuleTransaction picture, BusinessDate date, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        await using var context = picture.LedgerContext();
        return await Read(context, date, cancellationToken);
    }

    private static async Task<BusinessDateReport?> Read(LedgerDbContext context, BusinessDate date, CancellationToken cancellationToken)
    {
        var changes = await context.BusinessDateChanges.AsNoTracking().Where(row => row.BusinessDate == date).ToListAsync(cancellationToken);
        DateTimeOffset? At(BusinessDateState state) => changes.SingleOrDefault(row => row.State == state)?.ChangedAt;
        if (At(BusinessDateState.Open) is not { } openedAt)
        {
            return null;
        }

        var request = await context.CloseRequests.AsNoTracking()
            .Where(row => row.BusinessDate == date)
            .Select(row => new CloseRequestReport(row.RequestedBy, row.RequestedAt, row.State, row.RefusalReason, row.EndedAt))
            .SingleOrDefaultAsync(cancellationToken);
        return new BusinessDateReport(date, changes.Max(row => row.State), openedAt, At(BusinessDateState.Closing), At(BusinessDateState.Closed), request);
    }

    private CalendarPosition Position(BusinessDate date, DateTimeOffset at) =>
        new(calendar.IsDue(date, CalendarMode.RealCalendar, at), calendar.DueAt(date), calendar.DaysBehind(date, at));
}
