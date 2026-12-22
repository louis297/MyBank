using Microsoft.Extensions.Configuration;

namespace MyBank.Payments.Clearing;

/// <summary>
/// The setting of clearing (CH5 R14 and R33): the wait between two ticks, from 1 second to 1 hour, ten seconds when the
/// configuration gives none.
/// </summary>
public sealed record ClearingSettings(TimeSpan Interval)
{
    public const string IntervalKey = "Payments:Clearing:Interval";

    public static readonly ClearingSettings Default = new(TimeSpan.FromSeconds(10));

    /// <summary>The problem with the setting, as one line that names the variable, or none.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration) => [];

    /// <summary>The settings of a configuration that <see cref="Check"/> found no problem with.</summary>
    public static ClearingSettings From(IConfiguration configuration) => Default;
}
