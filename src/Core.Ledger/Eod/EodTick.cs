using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Eod;

/// <summary>
/// One tick of EOD (CL1 R20). It closes the business date when that is closing already, when it is due, or, in fast-forward, when an
/// operator asked; then it looks again, until there is nothing to close. So after an outage one tick closes each date that was
/// missed, in order, each by a close of its own: catch-up is this loop. It also brings the close requests to their outcome (R21).
/// </summary>
public sealed class EodTick
{
    /// <summary>The meter of the new core.</summary>
    public const string MeterName = "MyBank.Core";

    /// <summary>The counter of the business dates that EOD closed.</summary>
    public const string ClosedCounter = "mybank.core.business_dates.closed";

    /// <summary>The gauge of the business date, as the whole number yyyyMMdd.</summary>
    public const string BusinessDateGauge = "mybank.core.business_date";

    /// <summary>The gauge of whether the new core takes business: 1 or 0.</summary>
    public const string TakingBusinessGauge = "mybank.core.business_date.taking_business";

    /// <summary>The gauge of the days by which the business date is behind the calendar date. Recorded on the real calendar only.</summary>
    public const string DaysBehindGauge = "mybank.core.business_date.days_behind";

    private readonly ModuleContexts<LedgerDbContext> _contexts;
    private readonly BusinessDateReading _reading;
    private readonly BusinessDateClosing _closing;
    private readonly TimeProvider _time;
    private readonly ILogger<EodTick> _logger;
    private readonly Counter<long> _closed;
    private readonly Gauge<int> _businessDate;
    private readonly Gauge<int> _takingBusiness;
    private readonly Gauge<int> _daysBehind;

    public EodTick(
        ModuleContexts<LedgerDbContext> contexts, BusinessDateReading reading, BusinessDateClosing closing, TimeProvider time, IMeterFactory meters, ILogger<EodTick> logger)
    {
        ArgumentNullException.ThrowIfNull(meters);
        _contexts = contexts;
        _reading = reading;
        _closing = closing;
        _time = time;
        _logger = logger;
        var meter = meters.Create(MeterName);
        _closed = meter.CreateCounter<long>(ClosedCounter, description: "Business dates of the new core that EOD closed.");
        _businessDate = meter.CreateGauge<int>(BusinessDateGauge, description: "The new core's business date, as yyyyMMdd.");
        _takingBusiness = meter.CreateGauge<int>(TakingBusinessGauge, description: "Whether the new core takes business: 1 or 0.");
        _daysBehind = meter.CreateGauge<int>(DaysBehindGauge, unit: "d", description: "The days by which the new core's business date is behind the calendar date.");
    }

    /// <summary>Does the work of one tick.</summary>
    /// <param name="cancellationToken">Ends the tick after the step that is under way.</param>
    /// <param name="stepToken">Cuts off the step that is under way.</param>
    public async Task Run(CancellationToken cancellationToken, CancellationToken stepToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var picture = await _reading.Picture(stepToken);
        if (picture.Current?.Calendar is { DaysBehind: > 1 and var days })
        {
            _logger.LogWarning("The business date {BusinessDate} is {Days} days behind the calendar date.", picture.Current.Date, days);
        }

        while (picture.Current is { } current)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await EndDoneRequests(current.Date, stepToken);

            cancellationToken.ThrowIfCancellationRequested();
            var closed = await IsToClose(current, stepToken) && await Close(current.Date, stepToken);
            picture = await _reading.Picture(stepToken);
            if (!closed)
            {
                break;
            }
        }

        if (picture.Current is { } last)
        {
            Record(last, picture.IsTakingBusiness);
        }
    }

    /// <summary>
    /// Whether the business date is to close now. On the real calendar EOD asks nobody, and a request for a date that is not due is
    /// refused. In fast-forward it closes a date for a request alone.
    /// </summary>
    private async Task<bool> IsToClose(CurrentBusinessDate current, CancellationToken cancellationToken)
    {
        if (current.State == BusinessDateState.Closing)
        {
            // A close that stopped after its start. The close goes on from there.
            return true;
        }

        if (current.Calendar is { } position)
        {
            if (!position.IsDue)
            {
                await RefuseRequest(current.Date, cancellationToken);
            }

            return position.IsDue;
        }

        await using var context = _contexts.Create();
        return await context.CloseRequests.AsNoTracking().AnyAsync(row => row.BusinessDate == current.Date && row.State == CloseRequestState.Requested, cancellationToken);
    }

    /// <summary>Closes the business date, and says whether this close did.</summary>
    private async Task<bool> Close(BusinessDate date, CancellationToken cancellationToken)
    {
        if (await _closing.Close(date, cancellationToken) is not CloseOutcome.Closed)
        {
            return false;
        }

        _closed.Add(1);
        return true;
    }

    /// <summary>A close request is done once its date is before the business date (R21).</summary>
    private Task EndDoneRequests(BusinessDate businessDate, CancellationToken cancellationToken) =>
        End(rows => rows.Where(row => row.BusinessDate < businessDate), CloseRequestState.Done, null, cancellationToken);

    /// <summary>A request on the real calendar closes no date that is not due (R21).</summary>
    private async Task RefuseRequest(BusinessDate businessDate, CancellationToken cancellationToken)
    {
        if (await End(rows => rows.Where(row => row.BusinessDate == businessDate), CloseRequestState.Refused, CloseRefusalReason.NotDue, cancellationToken) > 0)
        {
            _logger.LogInformation("Refused the request to close the business date {BusinessDate}: {Reason}.", businessDate, StoreWords.Of(CloseRefusalReason.NotDue));
        }
    }

    /// <summary>Ends the requests that are still requested among some, and says how many. One that has ended stays as it is (R18).</summary>
    private async Task<int> End(
        Func<IQueryable<CloseRequestRecord>, IQueryable<CloseRequestRecord>> some, CloseRequestState state, CloseRefusalReason? reason, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var run = await _contexts.Run(
            (context, token) => some(context.CloseRequests)
                .Where(row => row.State == CloseRequestState.Requested)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, state).SetProperty(row => row.RefusalReason, reason).SetProperty(row => row.EndedAt, now), token),
            cancellationToken);
        if (run is UseCaseOutcome<int>.Done { Value: var ended })
        {
            return ended;
        }

        _logger.LogWarning("The close requests are not marked {State} yet: the store did not grant its locks three times.", StoreWords.Of(state));
        return 0;
    }

    private void Record(CurrentBusinessDate current, bool isTakingBusiness)
    {
        var day = current.Date.ToDateOnly();
        _businessDate.Record((day.Year * 10_000) + (day.Month * 100) + day.Day, new KeyValuePair<string, object?>("calendarMode", StoreWords.Of(current.First.Mode)));
        _takingBusiness.Record(isTakingBusiness ? 1 : 0);
        if (current.Calendar is { } position)
        {
            _daysBehind.Record(position.DaysBehind);
        }
    }
}
