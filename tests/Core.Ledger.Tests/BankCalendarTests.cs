using System.Globalization;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL1 R11 and R12: when a business date is due, and when the new core takes business. No test needs a database.</summary>
public sealed class BankCalendarTests
{
    [TestCase("2027-03-01", "00:00", "2027-03-01T11:00:00Z", TestName = "The midnight that ends it")]
    [TestCase("2027-04-03", "02:30", "2027-04-03T13:30:00Z", TestName = "A start time that occurs twice")]
    [TestCase("2027-09-25", "02:30", "2027-09-25T14:00:00Z", TestName = "A start time that does not occur")]
    [TestCase("2027-03-01", "23:59", "2027-03-02T10:59:00Z", TestName = "The last minute of the next day")]
    public void On_the_real_calendar_a_date_is_due_when_the_start_time_comes_on_the_next_day(string date, string startTime, string due)
    {
        var (calendar, day, at) = (Calendar(startTime), Date(date), At(due));

        Assert.That(calendar.DueAt(day), Is.EqualTo(at));
        Assert.That(calendar.DueAt(day).Offset, Is.EqualTo(TimeSpan.Zero));
        Assert.That(calendar.IsDue(day, CalendarMode.RealCalendar, at.AddSeconds(-1)), Is.False);
        Assert.That(calendar.IsDue(day, CalendarMode.RealCalendar, at), Is.True);
    }

    [Test]
    public void In_fast_forward_no_date_is_ever_due()
    {
        Assert.That(Calendar("00:00").IsDue(Date("2027-03-01"), CalendarMode.FastForward, At("2099-01-01T00:00:00Z")), Is.False);
        Assert.That(Calendar("00:00").IsDue(Date("9999-12-31"), CalendarMode.FastForward, At("2099-01-01T00:00:00Z")), Is.False);
    }

    [TestCase("2027-03-01T02:00:00Z", 0)]
    [TestCase("2027-03-01T10:59:59Z", 0)]
    [TestCase("2027-03-01T11:00:00Z", 1)]
    [TestCase("2027-03-04T02:00:00Z", 3)]
    public void The_days_behind_are_counted_from_the_calendar_date(string at, int days) =>
        Assert.That(Calendar("00:00").DaysBehind(Date("2027-03-01"), At(at)), Is.EqualTo(days));

    [TestCase("00:00", 0, 0)]
    [TestCase("02:30", 2, 30)]
    [TestCase("23:59", 23, 59)]
    public void A_start_time_is_a_time_of_day_to_the_minute(string text, int hour, int minute)
    {
        Assert.That(EodStartTime.TryOf(text, out var startTime), Is.True);
        Assert.That(startTime!.TimeOfDay, Is.EqualTo(new TimeOnly(hour, minute)));
    }

    [TestCase("24:00")]
    [TestCase("2:30")]
    [TestCase("02:30:00")]
    [TestCase("02:60")]
    [TestCase(" 02:30")]
    [TestCase("midnight")]
    [TestCase("")]
    [TestCase(null)]
    public void Text_of_another_form_makes_no_start_time(string? text)
    {
        Assert.That(EodStartTime.TryOf(text, out var startTime), Is.False);
        Assert.That(startTime, Is.Null);
    }

    [TestCase(null, false, NotTakingBusinessReason.NoBusinessDate)]
    [TestCase(BusinessDateState.Closing, false, NotTakingBusinessReason.Closing)]
    [TestCase(BusinessDateState.Closing, true, NotTakingBusinessReason.Closing)]
    [TestCase(BusinessDateState.Open, true, NotTakingBusinessReason.Due)]
    [TestCase(BusinessDateState.Open, false, null)]
    public void The_core_takes_business_on_a_date_that_is_open_and_not_due(BusinessDateState? state, bool isDue, NotTakingBusinessReason? reason) =>
        Assert.That(TakingBusiness.ReasonNotTo(state, isDue), Is.EqualTo(reason));

    private static BankCalendar Calendar(string startTime) =>
        new(FirstBusinessDate.Zone, EodStartTime.TryOf(startTime, out var parsed) ? parsed : throw new ArgumentException(startTime));

    private static BusinessDate Date(string text) => BusinessDate.FromDateOnly(DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture));

    private static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
}
