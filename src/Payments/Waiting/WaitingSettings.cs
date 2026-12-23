using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace MyBank.Payments.Waiting;

/// <summary>
/// The setting of the check payments:waiting (CH7 R31): how long waiting work may wait before the check counts it, from
/// 1 second to 1 day, five minutes when the configuration gives none.
/// </summary>
public sealed record WaitingSettings(TimeSpan Limit)
{
    public const string LimitKey = "Payments:Waiting:Limit";

    public static readonly WaitingSettings Default = new(TimeSpan.FromMinutes(5));

    private static readonly TimeSpan Shortest = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Longest = TimeSpan.FromDays(1);

    /// <summary>The problem with the setting, as one line that names the variable, or none.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration) =>
        configuration[LimitKey] is { } limit && Read(limit) is null
            ? [$"{LimitKey.Replace(":", "__", StringComparison.Ordinal)}: the limit of waiting work is a time span, from 00:00:01 to 1.00:00:00."]
            : [];

    /// <summary>The settings of a configuration that <see cref="Check"/> found no problem with.</summary>
    public static WaitingSettings From(IConfiguration configuration) =>
        configuration[LimitKey] is { } limit
            ? new(Read(limit) ?? throw new InvalidOperationException(Check(configuration)[0]))
            : Default;

    private static TimeSpan? Read(string text) =>
        TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var limit) && limit >= Shortest && limit <= Longest ? limit : null;
}
