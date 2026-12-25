namespace MyBank.Core.Interest;

/// <summary>What Core.Interest counts on the meter of the new core (PE2 R32).</summary>
public static class InterestMeter
{
    /// <summary>The counter of the accruals. It goes up by the number that a page wrote.</summary>
    public const string Accruals = "mybank.core.interest.accruals";
}
