using MyBank.Channels.Domain;
using MyBank.Primitives;

namespace MyBank.Channels.Tests;

/// <summary>CH8 R11, R14 and R15: the domain code of where a feed's business dates end, with values.</summary>
public class StatementDatesTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 23, 3, 14, 15, TimeSpan.Zero);
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    /// <summary>The five entries of the test list: 100.00 on the 5th, two on the 6th, none on the 7th, two on the 8th.</summary>
    private static readonly DatedEntry[] Five = [Entry(1, 5, 100m), Entry(2, 6, 70m), Entry(3, 6, 120m), Entry(4, 8, 100m), Entry(5, 8, 125m)];

    [Test]
    public void The_first_statement_is_of_the_first_entrys_booking_date_once_that_has_ended() =>
        Assert.That(StatementDates.First(December(5), December(8)), Is.EqualTo(December(5)));

    [Test]
    public void With_no_entry_the_first_statement_is_of_the_open_date() =>
        Assert.That(StatementDates.First(null, December(8)), Is.EqualTo(December(8)));

    [TestCase(8)]
    [TestCase(9)]
    public void With_a_first_entry_booked_on_the_open_date_or_after_it_the_first_statement_is_of_the_open_date(int day) =>
        Assert.That(StatementDates.First(December(day), December(8)), Is.EqualTo(December(8)));

    [Test]
    public void The_first_check_ends_every_date_from_the_first_entry_to_the_day_before_the_open_date()
    {
        var ended = End(next: null, businessDate: 8, FeedCut.Start(Nzd), Five);

        Assert.That(Days(ended), Is.EqualTo(new[] { (5, 0L, 1L, 0m, 100m), (6, 1L, 3L, 100m, 120m), (7, 3L, 3L, 120m, 120m) }));
        Assert.That(ended.NextStatementDate, Is.EqualTo(December(8)));
    }

    [Test]
    public void Each_day_has_a_statement_id_of_its_own_and_the_time_it_was_ended()
    {
        var ended = End(next: null, businessDate: 8, FeedCut.Start(Nzd), Five);

        Assert.That(ended.Days.Select(day => day.StatementId), Is.EqualTo(new[] { "s1", "s2", "s3" }));
        Assert.That(ended.Days.Select(day => day.EndedAt), Has.All.EqualTo(At));
    }

    [TestCase(8)]
    [TestCase(7)]
    public void A_business_date_that_is_not_after_the_next_statement_date_ends_nothing(int businessDate)
    {
        var ended = End(next: 8, businessDate, new FeedCut(3, Money.Of(120m, Nzd)), Five[3..]);

        Assert.That(ended.Days, Is.Empty);
        Assert.That(ended.NextStatementDate, Is.EqualTo(December(8)));
    }

    [Test]
    public void Two_dates_that_ended_at_once_are_two_days_and_the_second_has_no_entry()
    {
        var ended = End(next: 8, businessDate: 10, new FeedCut(3, Money.Of(120m, Nzd)), Five[3..]);

        Assert.That(Days(ended), Is.EqualTo(new[] { (8, 3L, 5L, 120m, 125m), (9, 5L, 5L, 125m, 125m) }));
        Assert.That(ended.NextStatementDate, Is.EqualTo(December(10)));
    }

    [Test]
    public void An_entry_that_came_late_is_in_the_first_date_that_had_not_ended()
    {
        var ended = End(next: 8, businessDate: 9, new FeedCut(3, Money.Of(120m, Nzd)), [.. Five[3..], Entry(6, 6, 130m)]);

        Assert.That(Days(ended), Is.EqualTo(new[] { (8, 3L, 6L, 120m, 130m) }));
    }

    [Test]
    public void A_booking_date_that_falls_stays_with_the_entry_before_it()
    {
        var ended = End(next: null, businessDate: 8, FeedCut.Start(Nzd), [Entry(1, 5, 10m), Entry(2, 7, 20m), Entry(3, 6, 30m)]);

        Assert.That(Days(ended), Is.EqualTo(new[] { (5, 0L, 1L, 0m, 10m), (6, 1L, 1L, 10m, 10m), (7, 1L, 3L, 10m, 30m) }));
    }

    [Test]
    public void An_entry_booked_ahead_of_the_business_date_is_in_no_day()
    {
        var ended = End(next: 7, businessDate: 8, FeedCut.Start(Nzd), [Entry(1, 9, 10m)]);

        Assert.That(Days(ended), Is.EqualTo(new[] { (7, 0L, 0L, 0m, 0m) }));
    }

    [Test]
    public void A_feed_with_no_entry_has_days_of_zero()
    {
        var ended = End(next: 6, businessDate: 8, FeedCut.Start(Nzd), []);

        Assert.That(Days(ended), Is.EqualTo(new[] { (6, 0L, 0L, 0m, 0m), (7, 0L, 0L, 0m, 0m) }));
    }

    [Test]
    public void The_start_of_a_feed_is_a_cut_at_0_with_zero_of_its_currency() =>
        Assert.That(FeedCut.Start(Currency.FromCode("JPY")), Is.EqualTo(new FeedCut(0, Money.Zero(Currency.FromCode("JPY")))));

    private static BusinessDate December(int day) => BusinessDate.Of(2026, 12, day);

    private static DatedEntry Entry(long number, int day, decimal balance) => new(number, December(day), Money.Of(balance, Nzd));

    private static EndedDates End(int? next, int businessDate, FeedCut lastCut, DatedEntry[] after)
    {
        var ids = 0;
        return StatementDates.End(next is { } day ? December(day) : null, December(businessDate), lastCut, after, () => $"s{++ids}", At);
    }

    private static IEnumerable<(int, long, long, decimal, decimal)> Days(EndedDates ended) => ended.Days.Select(day =>
        (day.Date.ToDateOnly().Day, day.AfterSequenceNumber, day.LastSequenceNumber, day.OpeningBalance.Amount, day.ClosingBalance.Amount));
}
