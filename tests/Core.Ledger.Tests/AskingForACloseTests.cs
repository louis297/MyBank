using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>PE3 R8: which business date a close request may name.</summary>
public sealed class AskingForACloseTests
{
    private static readonly BusinessDate Today = BusinessDate.Of(2027, 3, 1);

    [Test]
    public void In_fast_forward_it_is_the_business_date_or_one_of_the_366_days_after_it()
    {
        Assert.That(AskingForAClose.LatestDate(Today), Is.EqualTo(BusinessDate.Of(2028, 3, 1)));
        foreach (var days in new[] { 0, 1, 9, 366 })
        {
            Assert.That(AskingForAClose.ReasonNotTo(Today.AddDays(days), Today, CalendarMode.FastForward), Is.Null, $"{days} days on");
        }

        Assert.That(AskingForAClose.ReasonNotTo(Today.AddDays(367), Today, CalendarMode.FastForward), Is.EqualTo(NotToAskReason.TooFarAhead));
        Assert.That(AskingForAClose.ReasonNotTo(Today.AddDays(-1), Today, CalendarMode.FastForward), Is.EqualTo(NotToAskReason.AlreadyClosed));
    }

    [Test]
    public void On_the_real_calendar_it_is_the_business_date_alone()
    {
        Assert.That(AskingForAClose.ReasonNotTo(Today, Today, CalendarMode.RealCalendar), Is.Null);
        Assert.That(AskingForAClose.ReasonNotTo(Today.AddDays(1), Today, CalendarMode.RealCalendar), Is.EqualTo(NotToAskReason.NotTheBusinessDate));
        Assert.That(AskingForAClose.ReasonNotTo(Today.AddDays(367), Today, CalendarMode.RealCalendar), Is.EqualTo(NotToAskReason.NotTheBusinessDate));
        Assert.That(AskingForAClose.ReasonNotTo(Today.AddDays(-1), Today, CalendarMode.RealCalendar), Is.EqualTo(NotToAskReason.AlreadyClosed));
    }
}
