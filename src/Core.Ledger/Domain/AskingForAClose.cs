using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>Why the close of a business date may not be asked for (PE3 R8).</summary>
public enum NotToAskReason
{
    /// <summary>The date is before the business date.</summary>
    AlreadyClosed,

    /// <summary>The date is after the business date, and the core is on the real calendar.</summary>
    NotTheBusinessDate,

    /// <summary>The date is after the latest one that a request may name in fast-forward.</summary>
    TooFarAhead,
}

/// <summary>
/// Which business date a close request may name (PE3 R8). On the real calendar it is the business date alone. In fast-forward it may be a later
/// one, and the request then asks for the close of every business date up to it.
/// </summary>
public static class AskingForAClose
{
    /// <summary>How many days after the business date a request may name: a year is one request.</summary>
    public const int DaysAhead = 366;

    /// <summary>The latest date that a request may name in fast-forward.</summary>
    public static BusinessDate LatestDate(BusinessDate businessDate) => businessDate.AddDays(DaysAhead);

    /// <summary>Why the close of the date may not be asked for, or null when it may.</summary>
    public static NotToAskReason? ReasonNotTo(BusinessDate date, BusinessDate businessDate, CalendarMode mode)
    {
        if (date < businessDate)
        {
            return NotToAskReason.AlreadyClosed;
        }

        return mode switch
        {
            CalendarMode.RealCalendar when date > businessDate => NotToAskReason.NotTheBusinessDate,
            CalendarMode.FastForward when date > LatestDate(businessDate) => NotToAskReason.TooFarAhead,
            _ => null,
        };
    }
}
