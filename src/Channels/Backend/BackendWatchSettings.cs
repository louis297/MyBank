using Microsoft.Extensions.Configuration;
using MyBank.Platform;

namespace MyBank.Channels.Backend;

/// <summary>
/// The setting of the backend watch (CH9 R27): the wait between two questions, from 1 second to 1 hour, one minute when
/// the configuration gives none.
/// </summary>
public sealed record BackendWatchSettings(TimeSpan Interval)
{
    public const string IntervalKey = "Channels:BackendWatch:Interval";

    public static readonly BackendWatchSettings Default = new(TimeSpan.FromMinutes(1));

    /// <summary>The problem with the setting, if there is one, as one line that names the variable.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration) =>
        configuration[IntervalKey] is { } interval && IntervalSetting.Read(interval) is null
            ? [IntervalSetting.Problem(IntervalKey, "the backend watch")]
            : [];

    /// <summary>The setting of a configuration that <see cref="Check"/> found no problem with.</summary>
    public static BackendWatchSettings From(IConfiguration configuration) =>
        configuration[IntervalKey] is { } interval
            ? new(IntervalSetting.Read(interval) ?? throw new InvalidOperationException(Check(configuration)[0]))
            : Default;
}
