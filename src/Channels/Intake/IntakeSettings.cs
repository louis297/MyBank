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

    /// <summary>Each problem with the settings, as one line that names the variable (R50).</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration) => throw new NotImplementedException();

    /// <summary>The settings of a configuration that <see cref="Check"/> found no problem with.</summary>
    public static IntakeSettings From(IConfiguration configuration) => throw new NotImplementedException();
}
