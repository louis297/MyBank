using Microsoft.Extensions.Configuration;
using MyBank.Platform;

namespace MyBank.Core.Ledger.Eod;

/// <summary>
/// The setting of EOD in bank-worker (CL1 R20 and R28): the wait between two ticks, from 1 second to 1 hour, ten seconds when the
/// configuration gives none.
/// </summary>
public sealed record EodSettings(TimeSpan Interval)
{
    public const string IntervalKey = "Core:Eod:Interval";

    public static readonly EodSettings Default = new(TimeSpan.FromSeconds(10));

    /// <summary>The problem with the setting, as one line that names the variable, or none.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration) =>
        configuration[IntervalKey] is { } interval && IntervalSetting.Read(interval) is null
            ? [IntervalSetting.Problem(IntervalKey, "EOD")]
            : [];

    /// <summary>The settings of a configuration that <see cref="Check"/> found no problem with.</summary>
    public static EodSettings From(IConfiguration configuration) =>
        configuration[IntervalKey] is { } interval
            ? new(IntervalSetting.Read(interval) ?? throw new InvalidOperationException(Check(configuration)[0]))
            : Default;
}
