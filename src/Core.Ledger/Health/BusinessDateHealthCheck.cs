using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Store;

namespace MyBank.Core.Ledger.Health;

/// <summary>
/// The health check core:business-date (CL1 R24): healthy when the new core has no business date, and when it takes business;
/// degraded when it has a business date and takes no business on it, since the date is closing or due; and unhealthy when the store
/// did not answer within 5 seconds.
/// </summary>
public sealed class BusinessDateHealthCheck(BusinessDateReading reading) : IHealthCheck
{
    public const string Name = "core:business-date";

    /// <summary><c>none</c>, <c>open</c> or <c>closing</c>. With <c>none</c> there is no other field.</summary>
    public const string StateField = "state";

    public const string NoState = "none";
    public const string BusinessDateField = "businessDate";
    public const string CalendarModeField = "calendarMode";

    /// <summary>Whether the business date is due: <c>true</c> or <c>false</c>. On the real calendar only.</summary>
    public const string DueField = "due";

    /// <summary>By how many days the business date is behind the calendar date. On the real calendar only.</summary>
    public const string DaysBehindField = "daysBehind";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var picture = await reading.Picture(cancellationToken);
        if (picture.Current is not { } current)
        {
            return HealthCheckResult.Healthy(data: new Dictionary<string, object> { [StateField] = NoState });
        }

        var data = new Dictionary<string, object>
        {
            [StateField] = StoreWords.Of(current.State),
            [BusinessDateField] = current.Date.ToString(),
            [CalendarModeField] = StoreWords.Of(current.First.Mode),
        };
        if (current.Calendar is { } position)
        {
            data[DueField] = position.IsDue ? "true" : "false";
            data[DaysBehindField] = position.DaysBehind;
        }

        return picture.IsTakingBusiness
            ? HealthCheckResult.Healthy(data: data)
            : HealthCheckResult.Degraded("The new core takes no business on its business date.", data: data);
    }
}
