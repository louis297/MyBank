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
    public Task Run(CancellationToken cancellationToken, CancellationToken stepToken) => throw new NotImplementedException();
}
