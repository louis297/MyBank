using System.Globalization;
using Microsoft.Extensions.Configuration;
using MyBank.Platform;

namespace MyBank.Channels.Intake;

/// <summary>
/// The settings of intake (CH2 R32 and R50): the wait between two ticks, from 1 second to 1 hour, one minute when the
/// configuration gives none; and how many runs go on at once, from 1 to 32, 4 when it gives none.
/// </summary>
public sealed record IntakeSettings(TimeSpan Interval, int MaxConcurrentRuns, int BusinessDateJumpLimit)
{
    public const string IntervalKey = "Channels:Intake:Interval";
    public const string MaxConcurrentRunsKey = "Channels:Intake:MaxConcurrentRuns";
    public const string BusinessDateJumpLimitKey = "Channels:Intake:BusinessDateJumpLimit";

    public static readonly IntakeSettings Default = new(TimeSpan.FromMinutes(1), 4, 5);

    /// <summary>Each problem with the settings, as one line that names the variable (R50).</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration)
    {
        var problems = new List<string>();
        if (configuration[IntervalKey] is { } interval && IntervalSetting.Read(interval) is null)
        {
            problems.Add(IntervalSetting.Problem(IntervalKey, "intake"));
        }

        if (configuration[MaxConcurrentRunsKey] is { } runs && ReadRuns(runs) is null)
        {
            problems.Add($"{Variable(MaxConcurrentRunsKey)}: the number of runs of intake at once is a whole number from 1 to 32.");
        }

        return problems;
    }

    /// <summary>The settings of a configuration that <see cref="Check"/> found no problem with.</summary>
    public static IntakeSettings From(IConfiguration configuration) => new(
        configuration[IntervalKey] is { } interval ? IntervalSetting.Read(interval) ?? throw new InvalidOperationException(Check(configuration)[0]) : Default.Interval,
        configuration[MaxConcurrentRunsKey] is { } runs ? ReadRuns(runs) ?? throw new InvalidOperationException(Check(configuration)[^1]) : Default.MaxConcurrentRuns,
        Default.BusinessDateJumpLimit);

    private static int? ReadRuns(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var runs) && runs is >= 1 and <= 32 ? runs : null;

    private static string Variable(string key) => key.Replace(":", "__", StringComparison.Ordinal);
}
