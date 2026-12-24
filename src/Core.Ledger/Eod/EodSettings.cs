namespace MyBank.Core.Ledger.Eod;

/// <summary>The setting of EOD (CL1 R20 and R28): the wait between two ticks, ten seconds when the configuration gives none.</summary>
public sealed record EodSettings(TimeSpan Interval)
{
    public static readonly EodSettings Default = new(TimeSpan.FromSeconds(10));
}
