using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// Where a business date stands against the real calendar (CL1 R11): when it is due, and by how many days it is behind. It is given
/// the instant, and reads no clock.
/// </summary>
/// <param name="Zone">The bank's time zone.</param>
/// <param name="StartTime">The EOD start time.</param>
public sealed record BankCalendar(BankTimeZone Zone, EodStartTime StartTime)
{
    /// <summary>The instant at which the business date is due: when the EOD start time comes on the calendar date after it.</summary>
    public DateTimeOffset DueAt(BusinessDate date) => Zone.InstantOf(date.AddDays(1).ToDateOnly(), StartTime.TimeOfDay);

    /// <summary>Whether the business date is due at the instant. In fast-forward none ever is.</summary>
    public bool IsDue(BusinessDate date, CalendarMode mode, DateTimeOffset at) => mode == CalendarMode.RealCalendar && at >= DueAt(date);

    /// <summary>The number of days by which the business date is behind the calendar date at the instant.</summary>
    public int DaysBehind(BusinessDate date, DateTimeOffset at) => Zone.DateAt(at).DayNumber - date.ToDateOnly().DayNumber;
}
