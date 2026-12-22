using Microsoft.Extensions.Configuration;
using MyBank.Platform;

namespace MyBank.Payments.Completion;

/// <summary>
/// The setting of completion (CH4 R24 and R47): the wait between two ticks, from 1 second to 1 hour, one minute when the
/// configuration gives none.
/// </summary>
public sealed record CompletionSettings(TimeSpan Interval)
{
    public const string IntervalKey = "Payments:Completion:Interval";

    public static readonly CompletionSettings Default = new(TimeSpan.FromMinutes(1));

    /// <summary>The problem with the setting, as one line that names the variable, or none.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration) =>
        configuration[IntervalKey] is { } interval && IntervalSetting.Read(interval) is null
            ? [IntervalSetting.Problem(IntervalKey, "completion")]
            : [];

    /// <summary>The settings of a configuration that <see cref="Check"/> found no problem with.</summary>
    public static CompletionSettings From(IConfiguration configuration) =>
        configuration[IntervalKey] is { } interval
            ? new(IntervalSetting.Read(interval) ?? throw new InvalidOperationException(Check(configuration)[0]))
            : Default;
}
