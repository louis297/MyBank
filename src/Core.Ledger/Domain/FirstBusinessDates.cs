using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>Whether a first business date may be set (CL1 R10).</summary>
public static class FirstBusinessDates
{
    /// <summary>
    /// Whether the date is one that the bank has not reached: on the real calendar, a date after the calendar date at the instant.
    /// In fast-forward no date is compared with a clock.
    /// </summary>
    /// <param name="date">The date that is to be the first business date.</param>
    /// <param name="mode">The calendar mode that is asked for with it.</param>
    /// <param name="zone">The bank's time zone.</param>
    /// <param name="at">The system time.</param>
    /// <param name="calendarDate">The calendar date in the zone at the instant.</param>
    public static bool IsLaterThanTheCalendar(BusinessDate date, CalendarMode mode, BankTimeZone zone, DateTimeOffset at, out DateOnly calendarDate)
    {
        ArgumentNullException.ThrowIfNull(zone);
        calendarDate = zone.DateAt(at);
        return mode == CalendarMode.RealCalendar && date.ToDateOnly() > calendarDate;
    }
}
