using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>Why a business date is not the one that is closing (PE3 R5).</summary>
public enum NotClosingReason
{
    NoBusinessDate,

    /// <summary>It is the business date, and nobody has started its close.</summary>
    Open,

    /// <summary>It is before the business date.</summary>
    Closed,

    /// <summary>It is after the business date.</summary>
    NotReached,
}

/// <summary>Whether a business date is the one that is closing, which EOD and nobody else writes on (ADR 0003 point 34, PE3 R5).</summary>
public static class ClosingDate
{
    /// <summary>Why it is not, or null when it is.</summary>
    /// <param name="date">The date that a run believes that it is closing.</param>
    /// <param name="businessDate">The business date, or null when the core has none.</param>
    /// <param name="state">The state of the business date.</param>
    public static NotClosingReason? ReasonNotTo(BusinessDate date, BusinessDate? businessDate, BusinessDateState? state) => businessDate switch
    {
        null => NotClosingReason.NoBusinessDate,
        { } current when date < current => NotClosingReason.Closed,
        { } current when date > current => NotClosingReason.NotReached,
        _ => state == BusinessDateState.Closing ? null : NotClosingReason.Open,
    };
}
