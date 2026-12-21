using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace MyBank.Channels.Intake;

/// <summary>
/// The settings of intake (CH2 R32 and R50): the wait between two ticks, from 1 second to 1 hour, one minute when the
/// configuration gives none; and how many runs go on at once, from 1 to 32, 4 when it gives none.
/// </summary>
public sealed record IntakeSettings(TimeSpan Interval, int MaxConcurrentRuns)
{
    public const string IntervalKey = "Channels:Intake:Interval";
    public const string MaxConcurrentRunsKey = "Channels:Intake:MaxConcurrentRuns";

    public static readonly IntakeSettings Default = new(TimeSpan.FromMinutes(1), 4);

    private static readonly TimeSpan ShortestInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongestInterval = TimeSpan.FromHours(1);

    /// <summary>Each problem with the settings, as one line that names the variable (R50).</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration)
    {
        var problems = new List<string>();
        if (configuration[IntervalKey] is { } interval && ReadInterval(interval) is null)
        {
            problems.Add($"{Variable(IntervalKey)}: the interval of intake is a time span written hh:mm:ss, from 00:00:01 to 01:00:00.");
        }

        if (configuration[MaxConcurrentRunsKey] is { } runs && ReadRuns(runs) is null)
        {
            problems.Add($"{Variable(MaxConcurrentRunsKey)}: the number of runs of intake at once is a whole number from 1 to 32.");
        }

        return problems;
    }

    /// <summary>The settings of a configuration that <see cref="Check"/> found no problem with.</summary>
    public static IntakeSettings From(IConfiguration configuration) => new(
        configuration[IntervalKey] is { } interval ? ReadInterval(interval) ?? throw new InvalidOperationException(Check(configuration)[0]) : Default.Interval,
        configuration[MaxConcurrentRunsKey] is { } runs ? ReadRuns(runs) ?? throw new InvalidOperationException(Check(configuration)[^1]) : Default.MaxConcurrentRuns);

    private static TimeSpan? ReadInterval(string text) =>
        TimeSpan.TryParseExact(text, @"hh\:mm\:ss", CultureInfo.InvariantCulture, out var interval) && interval >= ShortestInterval && interval <= LongestInterval
            ? interval
            : null;

    private static int? ReadRuns(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var runs) && runs is >= 1 and <= 32 ? runs : null;

    private static string Variable(string key) => key.Replace(":", "__", StringComparison.Ordinal);
}
