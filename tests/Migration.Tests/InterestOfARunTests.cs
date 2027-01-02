using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>
/// MG8 R26: the interest that only the new core pays, by hand. 10,000.00 at 3.65% earns 1.00 a day, and the run from 2026-12-06 to 2027-01-04 has 26 days before its
/// payment date.
/// </summary>
public sealed class InterestOfARunTests
{
    private static readonly DatesOfARun Dates = DatesOfARun.Of(BusinessDate.Of(2026, 12, 5), BusinessDate.Of(2027, 1, 4));

    private static decimal Earned(decimal balance, params MovementOfARun[] movements) => InterestOfARun.Earned(0, balance, movements, _ => 3.65m, Dates);

    private static MovementOfARun On(int month, int day, decimal amount) => new(BusinessDate.Of(month == 1 ? 2027 : 2026, month, day), amount);

    [Test]
    public void Each_date_before_the_payment_date_earns_on_the_balance() => Assert.That(Earned(10_000m), Is.EqualTo(26m));

    [Test]
    public void What_comes_counts_from_its_value_date_and_what_goes_no_longer_does()
    {
        // 22 days of 1,000.00 more, and 2 days of 5,000.00 less.
        Assert.That(Earned(10_000m, On(12, 10, 1_000m), On(12, 30, -5_000m)), Is.EqualTo(26m + 2.20m - 1.00m));
    }

    [Test]
    public void What_comes_on_the_payment_date_or_after_it_earns_nothing_yet() => Assert.That(Earned(10_000m, On(1, 1, 1_000m), On(1, 2, 1_000m)), Is.EqualTo(26m));

    [Test]
    public void Each_date_has_the_rate_of_its_own()
    {
        var earned = InterestOfARun.Earned(0, 10_000m, [], date => date < BusinessDate.Of(2026, 12, 16) ? 3.65m : 7.30m, Dates);

        Assert.That(earned, Is.EqualTo(10m + 32m));
    }

    [Test]
    public void What_the_account_brought_is_in_it_and_a_run_that_begins_on_the_payment_date_adds_nothing()
    {
        Assert.That(InterestOfARun.Earned(1.234m, 10_000m, [], _ => 3.65m, Dates), Is.EqualTo(27.234m));
        Assert.That(InterestOfARun.Earned(1.234m, 10_000m, [], _ => 3.65m, DatesOfARun.Of(BusinessDate.Of(2026, 12, 31), BusinessDate.Of(2027, 1, 4))), Is.EqualTo(1.234m));
    }
}
