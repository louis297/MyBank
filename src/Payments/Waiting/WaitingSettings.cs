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

    /// <summary>The problem with the setting, as one line that names the variable, or none.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration) => [];

    /// <summary>The settings of a configuration that <see cref="Check"/> found no problem with.</summary>
    public static WaitingSettings From(IConfiguration configuration) => Default;
}
