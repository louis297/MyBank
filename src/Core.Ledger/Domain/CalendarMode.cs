namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// Whether the new core follows the real calendar (ADR 0003 points 25 to 27). It is chosen with the first business date, and never
/// changes.
/// </summary>
public enum CalendarMode
{
    /// <summary>A business date closes only when it is due.</summary>
    RealCalendar,

    /// <summary>A business date closes when a test or an operator asks.</summary>
    FastForward,
}
