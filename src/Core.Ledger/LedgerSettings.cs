using Microsoft.Extensions.Configuration;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Ledger;

/// <summary>
/// The settings of the ledger in both hosts (CL1 R28): the bank's time zone, which has no default, and the EOD start time, which is
/// midnight when the configuration gives none. Both hosts of one bank are given the same.
/// </summary>
public static class LedgerSettings
{
    public const string TimeZoneKey = "Bank:TimeZone";
    public const string StartTimeKey = "Core:Eod:StartTime";

    /// <summary>The bank's calendar of a configuration that the host found no problem with.</summary>
    public static BankCalendar CalendarFrom(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return ZoneOf(configuration) is { } zone && StartTimeOf(configuration) is { } startTime
            ? new BankCalendar(zone, startTime)
            : throw new InvalidOperationException($"The settings {TimeZoneKey} and {StartTimeKey} give no bank calendar.");
    }

    private static BankTimeZone? ZoneOf(IConfiguration configuration) => BankTimeZone.TryOf(configuration[TimeZoneKey], out var zone) ? zone : null;

    private static EodStartTime? StartTimeOf(IConfiguration configuration) =>
        configuration[StartTimeKey] is not { } text ? EodStartTime.Midnight : EodStartTime.TryOf(text, out var startTime) ? startTime : null;
}
