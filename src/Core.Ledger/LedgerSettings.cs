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

    /// <summary>The problems with the settings, each as one line that names the variable, or none.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var problems = new List<string>();
        if (ZoneOf(configuration) is null)
        {
            problems.Add("Bank__TimeZone: the bank's time zone is the id of a time zone that this machine has the rules of, such as Pacific/Auckland. It has no default.");
        }

        if (StartTimeOf(configuration) is null)
        {
            problems.Add("Core__Eod__StartTime: the EOD start time is a time of day written HH:mm, from 00:00 to 23:59.");
        }

        return problems;
    }

    /// <summary>The bank's calendar of a configuration that <see cref="Check"/> found no problem with.</summary>
    public static BankCalendar CalendarFrom(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return ZoneOf(configuration) is { } zone && StartTimeOf(configuration) is { } startTime
            ? new BankCalendar(zone, startTime)
            : throw new InvalidOperationException(string.Join(' ', Check(configuration)));
    }

    private static BankTimeZone? ZoneOf(IConfiguration configuration) => BankTimeZone.TryOf(configuration[TimeZoneKey], out var zone) ? zone : null;

    private static EodStartTime? StartTimeOf(IConfiguration configuration) =>
        configuration[StartTimeKey] is not { } text ? EodStartTime.Midnight : EodStartTime.TryOf(text, out var startTime) ? startTime : null;
}
