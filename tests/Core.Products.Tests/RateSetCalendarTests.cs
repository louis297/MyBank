using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Products.Tests;

/// <summary>PE1 R10 and R11: the numbers of rate sets, which rate set of a product holds on a date, and how long each holds.</summary>
public sealed class RateSetCalendarTests
{
    /// <summary>The rate sets of "What was found" in PE1.</summary>
    private static readonly RateSetStart[] Four = [Start(1, 2026, 11, 1), Start(2, 2026, 12, 1), Start(3, 2026, 12, 1), Start(4, 2026, 11, 20)];

    [TestCase(2026, 10, 31, null)]
    [TestCase(2026, 11, 1, 1)]
    [TestCase(2026, 11, 19, 1)]
    [TestCase(2026, 11, 20, 4)]
    [TestCase(2026, 11, 30, 4)]
    [TestCase(2026, 12, 1, 3)]
    [TestCase(2027, 6, 1, 3)]
    public void The_one_that_stands_with_the_latest_date_not_after_a_date_holds_on_it(int year, int month, int day, int? number) =>
        Assert.That(RateSetCalendar.HoldingOn(Four, BusinessDate.Of(year, month, day))?.Value, Is.EqualTo(number));

    [Test]
    public void Each_holds_to_the_day_before_the_next_that_stands_or_is_replaced() =>
        Assert.That(RateSetCalendar.Spans(Four), Is.EquivalentTo(new Dictionary<RateSetNumber, RateSetSpan>
        {
            [RateSetNumber.Of(1)] = new RateSetSpan.HoldsTo(BusinessDate.Of(2026, 11, 19)),
            [RateSetNumber.Of(2)] = new RateSetSpan.ReplacedBy(RateSetNumber.Of(3)),
            [RateSetNumber.Of(3)] = new RateSetSpan.NothingEndsIt(),
            [RateSetNumber.Of(4)] = new RateSetSpan.HoldsTo(BusinessDate.Of(2026, 11, 30)),
        }));

    [Test]
    public void The_first_alone_holds_from_its_date_on_and_nothing_ends_it()
    {
        var first = new[] { Start(1, 2026, 11, 1) };

        Assert.That(RateSetCalendar.HoldingOn(first, BusinessDate.Of(2026, 11, 1)), Is.EqualTo(RateSetNumber.First));
        Assert.That(RateSetCalendar.HoldingOn(first, BusinessDate.Of(2036, 11, 1)), Is.EqualTo(RateSetNumber.First));
        Assert.That(RateSetCalendar.Spans(first), Is.EquivalentTo(new Dictionary<RateSetNumber, RateSetSpan> { [RateSetNumber.First] = new RateSetSpan.NothingEndsIt() }));
    }

    [Test]
    public void Of_three_from_one_date_each_is_replaced_by_the_next_and_the_last_holds()
    {
        var sets = new[] { Start(4, 2026, 12, 1), Start(2, 2026, 12, 1), Start(1, 2026, 11, 1), Start(3, 2026, 12, 1) };

        Assert.That(RateSetCalendar.HoldingOn(sets, BusinessDate.Of(2026, 12, 1)), Is.EqualTo(RateSetNumber.Of(4)));
        Assert.That(RateSetCalendar.Spans(sets), Is.EquivalentTo(new Dictionary<RateSetNumber, RateSetSpan>
        {
            [RateSetNumber.Of(1)] = new RateSetSpan.HoldsTo(BusinessDate.Of(2026, 11, 30)),
            [RateSetNumber.Of(2)] = new RateSetSpan.ReplacedBy(RateSetNumber.Of(3)),
            [RateSetNumber.Of(3)] = new RateSetSpan.ReplacedBy(RateSetNumber.Of(4)),
            [RateSetNumber.Of(4)] = new RateSetSpan.NothingEndsIt(),
        }));
    }

    [Test]
    public void With_none_none_holds()
    {
        Assert.That(RateSetCalendar.HoldingOn([], BusinessDate.Of(2026, 12, 1)), Is.Null);
        Assert.That(RateSetCalendar.Spans([]), Is.Empty);
    }

    [Test]
    public void The_numbers_are_from_1_and_each_has_a_next()
    {
        Assert.That(RateSetNumber.First.Value, Is.EqualTo(1));
        Assert.That(RateSetNumber.First.Next(), Is.EqualTo(RateSetNumber.Of(2)));
        Assert.That(() => RateSetNumber.Of(0), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    private static RateSetStart Start(int number, int year, int month, int day) => new(RateSetNumber.Of(number), BusinessDate.Of(year, month, day));
}
