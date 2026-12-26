using MyBank.Core.Interest.Tax.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE4 R12, for its domain code: which tax data record of a customer holds, and how long.</summary>
public sealed class TaxDataCalendarTests
{
    private static readonly TaxDataStart[] Records = [Record(1, "2026-11-01"), Record(2, "2026-12-15"), Record(3, "2026-12-15")];

    [TestCase("2026-10-31", null)]
    [TestCase("2026-11-01", 1)]
    [TestCase("2026-12-14", 1)]
    [TestCase("2026-12-15", 3)]
    [TestCase("2030-01-01", 3)]
    public void The_record_that_holds_is_the_one_that_stands_with_the_latest_date_not_after_it(string date, int? number) =>
        Assert.That(TaxDataCalendar.HoldingOn(Records, Date(date))?.Value, Is.EqualTo(number));

    [Test]
    public void A_record_holds_to_the_day_before_the_next_that_stands_unless_it_was_replaced()
    {
        Assert.That(TaxDataCalendar.Spans(Records), Is.EquivalentTo(new Dictionary<TaxDataNumber, TaxDataSpan>
        {
            [TaxDataNumber.Of(1)] = new TaxDataSpan.HoldsTo(Date("2026-12-14")),
            [TaxDataNumber.Of(2)] = new TaxDataSpan.ReplacedBy(TaxDataNumber.Of(3)),
            [TaxDataNumber.Of(3)] = new TaxDataSpan.NothingEndsIt(),
        }));
    }

    [Test]
    public void The_dates_decide_and_not_the_order_in_which_the_records_were_written()
    {
        TaxDataStart[] records = [Record(1, "2026-12-15"), Record(2, "2026-11-20"), Record(3, "2026-11-20"), Record(4, "2026-12-01")];

        Assert.That(TaxDataCalendar.HoldingOn(records, Date("2026-11-30"))?.Value, Is.EqualTo(3));
        Assert.That(TaxDataCalendar.HoldingOn(records, Date("2026-12-14"))?.Value, Is.EqualTo(4));
        Assert.That(TaxDataCalendar.HoldingOn(records, Date("2026-12-15"))?.Value, Is.EqualTo(1));
        Assert.That(TaxDataCalendar.Spans(records)[TaxDataNumber.Of(4)], Is.EqualTo(new TaxDataSpan.HoldsTo(Date("2026-12-14"))));
    }

    [Test]
    public void A_customer_with_no_record_has_none_that_holds()
    {
        Assert.That(TaxDataCalendar.HoldingOn([], Date("2026-11-01")), Is.Null);
        Assert.That(TaxDataCalendar.Spans([]), Is.Empty);
    }

    private static TaxDataStart Record(int number, string holdsFrom) => new(TaxDataNumber.Of(number), Date(holdsFrom));

    private static BusinessDate Date(string date) => BusinessDate.FromDateOnly(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture));
}
