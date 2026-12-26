namespace MyBank.Core.Interest;

/// <summary>What Core.Interest counts on the meter of the new core (PE2 R32, PE6 R26, PE4 R24).</summary>
public static class InterestMeter
{
    /// <summary>The counter of the accruals. It goes up by the number that a page wrote.</summary>
    public const string Accruals = "mybank.core.interest.accruals";

    /// <summary>The counter of the interest adjustments. It goes up by the number that a page wrote.</summary>
    public const string Adjustments = "mybank.core.interest.adjustments";

    /// <summary>The counter of the interest payments. It goes up by 1 with each, with the attribute <see cref="Occasion"/>.</summary>
    public const string Payments = "mybank.core.interest.payments";

    /// <summary>The counter of the withholdings. It goes up by 1 with each, with the attribute <see cref="Treatment"/>.</summary>
    public const string Withholdings = "mybank.core.interest.withholdings";

    /// <summary>By which treatment tax was withheld, in the word of the treatment.</summary>
    public const string Treatment = "treatment";

    /// <summary>What an interest payment was made for: <see cref="Cycle"/> or <see cref="OffCycle"/>.</summary>
    public const string Occasion = "occasion";

    public const string Cycle = "cycle";
    public const string OffCycle = "offCycle";
}
