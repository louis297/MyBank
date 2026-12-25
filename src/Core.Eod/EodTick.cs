using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Store;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Eod;

/// <summary>
/// One tick of EOD (CL1 R20, PE3 R17). It closes the business date when that is closing already, when it is due, or, in fast-forward, when an
/// operator asked for its close or for that of a later date; then it looks again, until there is nothing to close. So after an outage one tick closes each date that was
/// missed, in order, each by a run of its own (PE3 R13): catch-up is this loop. It also brings the close requests to their outcome (R21).
/// </summary>
public sealed class EodTick
{
    /// <summary>The name of the EOD lock (PE3 R16).</summary>
    public const string LockName = "MyBank.Core.Eod";

    /// <summary>The counter of the business dates that EOD closed.</summary>
    public const string ClosedCounter = "mybank.core.business_dates.closed";

    /// <summary>The gauge of the business date, as the whole number yyyyMMdd.</summary>
    public const string BusinessDateGauge = "mybank.core.business_date";

    /// <summary>The gauge of whether the new core takes business: 1 or 0.</summary>
    public const string TakingBusinessGauge = "mybank.core.business_date.taking_business";

    /// <summary>The gauge of the days by which the business date is behind the calendar date. Recorded on the real calendar only.</summary>
    public const string DaysBehindGauge = "mybank.core.business_date.days_behind";

    private readonly ModuleContexts<EodDbContext> _contexts;
    private readonly BusinessDateReading _reading;
    private readonly CloseRequestsForEod _requests;
    private readonly EodRunning _running;
    private readonly ILogger<EodTick> _logger;
    private readonly Counter<long> _closed;
    private readonly Gauge<int> _businessDate;
    private readonly Gauge<int> _takingBusiness;
    private readonly Gauge<int> _daysBehind;

    public EodTick(
        ModuleContexts<EodDbContext> contexts, BusinessDateReading reading, CloseRequestsForEod requests, EodRunning running, IMeterFactory meters, ILogger<EodTick> logger)
    {
        ArgumentNullException.ThrowIfNull(meters);
        _contexts = contexts;
        _reading = reading;
        _requests = requests;
        _running = running;
        _logger = logger;
        var meter = meters.Create(LedgerMeter.Name);
        _closed = meter.CreateCounter<long>(ClosedCounter, description: "Business dates of the new core that EOD closed.");
        _businessDate = meter.CreateGauge<int>(BusinessDateGauge, description: "The new core's business date, as yyyyMMdd.");
        _takingBusiness = meter.CreateGauge<int>(TakingBusinessGauge, description: "Whether the new core takes business: 1 or 0.");
        _daysBehind = meter.CreateGauge<int>(DaysBehindGauge, unit: "d", description: "The days by which the new core's business date is behind the calendar date.");
    }

    /// <summary>Does the work of one tick, or nothing when another has the EOD lock (PE3 R16).</summary>
    /// <param name="cancellationToken">Ends the tick after the step that is under way.</param>
    /// <param name="stepToken">Cuts off the step that is under way.</param>
    public async Task Run(CancellationToken cancellationToken, CancellationToken stepToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // The transactions of the tick are made on other connections. This one holds the lock, and SQL Server lets the lock go with it.
        await using var connection = await _contexts.OpenConnection(stepToken);
        await using var held = await SessionLock.TryTake(connection, LockName, stepToken);
        if (held is null)
        {
            _logger.LogDebug("Another EOD is at work. This tick does nothing.");
            return;
        }

        var picture = await _reading.Picture(stepToken);
        if (picture.Current?.Calendar is { DaysBehind: > 1 and var days })
        {
            _logger.LogWarning("The business date {BusinessDate} is {Days} days behind the calendar date.", picture.Current.Date, days);
        }

        while (picture.Current is { } current)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await _requests.EndThoseOfClosedDates(current.Date, stepToken);

            cancellationToken.ThrowIfCancellationRequested();
            var closed = await IsToClose(current, stepToken) && await Close(current.Date, cancellationToken, stepToken);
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
    /// refused. In fast-forward it closes a date for a request alone, which names that date or a later one (PE3 R8).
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
                await _requests.Refuse(current.Date, cancellationToken);
            }

            return position.IsDue;
        }

        return await _requests.LatestAskedFor(current.Date, cancellationToken) is not null;
    }

    /// <summary>Makes the run of the business date, and says whether it closed the date.</summary>
    private async Task<bool> Close(BusinessDate date, CancellationToken cancellationToken, CancellationToken stepToken)
    {
        if (await _running.Run(date, cancellationToken, stepToken) is not EodRunOutcome.Closed)
        {
            return false;
        }

        _closed.Add(1);
        return true;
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
