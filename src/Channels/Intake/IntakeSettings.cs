using System.Globalization;
using Microsoft.Extensions.Configuration;
using MyBank.Platform;

namespace MyBank.Channels.Intake;

/// <summary>
/// The settings of intake (CH2 R32 and R50): the wait between two ticks, from 1 second to 1 hour, one minute when the
/// configuration gives none; and how many runs go on at once, from 1 to 32, 4 when it gives none. And of CH10 R31: by how many days
/// the backend's business date may move on, from 1 to 366, 5 when it gives none, before the move is a jump.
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

        if (configuration[MaxConcurrentRunsKey] is { } runs && Read(runs, MostRuns) is null)
        {
            problems.Add($"{Variable(MaxConcurrentRunsKey)}: the number of runs of intake at once is a whole number from 1 to {MostRuns}.");
        }

        if (configuration[BusinessDateJumpLimitKey] is { } limit && Read(limit, LongestLimit) is null)
        {
            problems.Add($"{Variable(BusinessDateJumpLimitKey)}: the days by which the business date may move on are a whole number from 1 to {LongestLimit}.");
        }

        return problems;
    }

    /// <summary>The settings of a configuration that <see cref="Check"/> found no problem with.</summary>
    public static IntakeSettings From(IConfiguration configuration)
    {
        if (Check(configuration) is [var problem, ..])
        {
            throw new InvalidOperationException(problem);
        }

        return new(
            configuration[IntervalKey] is { } interval ? IntervalSetting.Read(interval)!.Value : Default.Interval,
            configuration[MaxConcurrentRunsKey] is { } runs ? Read(runs, MostRuns)!.Value : Default.MaxConcurrentRuns,
            configuration[BusinessDateJumpLimitKey] is { } limit ? Read(limit, LongestLimit)!.Value : Default.BusinessDateJumpLimit);
    }

    private const int MostRuns = 32;
    private const int LongestLimit = 366;

    private static int? Read(string text, int most) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= most ? number : null;

    private static string Variable(string key) => key.Replace(":", "__", StringComparison.Ordinal);
}
