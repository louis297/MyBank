namespace MyBank.Core.Ledger.Domain;

/// <summary>Why the new core is not taking business (CL1 R12).</summary>
public enum NotTakingBusinessReason
{
    NoBusinessDate,

    /// <summary>EOD has started on the business date, and has not finished.</summary>
    Closing,

    /// <summary>The business date is due, whether or not EOD has started on it.</summary>
    Due,
}

/// <summary>Whether the new core takes business (ADR 0003 points 23 and 33, CL1 R12).</summary>
public static class TakingBusiness
{
    /// <summary>Why it takes none, or null when it takes business. A date that is closing and due is closing.</summary>
    /// <param name="state">The state of the business date, or null when the core has none.</param>
    /// <param name="isDue">Whether the business date is due.</param>
    public static NotTakingBusinessReason? ReasonNotTo(BusinessDateState? state, bool isDue) => (state, isDue) switch
    {
        (null, _) => NotTakingBusinessReason.NoBusinessDate,
        (BusinessDateState.Open, false) => null,
        (BusinessDateState.Open, true) => NotTakingBusinessReason.Due,
        _ => NotTakingBusinessReason.Closing,
    };
}
