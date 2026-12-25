using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Ledger.BusinessDates;

namespace MyBank.Core.Eod.Health;

/// <summary>
/// The health check core:eod (PE3 R25): degraded while the business date is closing, with the step at which its run stands, so that a run that
/// stands at one step for hours is seen, whether the step fails or no bank-worker runs. It is healthy when the core has no business date and when
/// its date is open, and unhealthy when the store did not answer within 5 seconds. It says nothing of a date that is due and not yet closing.
/// </summary>
public sealed class EodHealthCheck : IHealthCheck
{
    public const string Name = "core:eod";

    /// <summary><c>none</c>, <c>notUnderWay</c> or <c>underWay</c>. Only with <c>underWay</c> there are other fields.</summary>
    public const string RunField = "run";

    public const string NoRun = "none";
    public const string NotUnderWay = "notUnderWay";
    public const string UnderWay = "underWay";
    public const string BusinessDateField = "businessDate";

    /// <summary>The system time at which the close of the date started.</summary>
    public const string ClosingSinceField = "closingSinceDateTime";

    /// <summary>The first step of the list that has not ended. Left out when only the finish is left.</summary>
    public const string StepField = "step";

    /// <summary>Whether that step has begun: <c>true</c> or <c>false</c>. Left out with the step.</summary>
    public const string StepBegunField = "stepBegun";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly BusinessDateReading _dates;
    private readonly RunReading _runs;

    public EodHealthCheck(BusinessDateReading dates, RunReading runs) => (_dates, _runs) = (dates, runs);

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
