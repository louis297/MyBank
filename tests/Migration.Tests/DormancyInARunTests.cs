using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>MG8 R26: whether the new core has to make an account dormant in a run from 2026-12-06 to 2027-01-04.</summary>
public sealed class DormancyInARunTests
{
    private static readonly DatesOfARun Dates = DatesOfARun.Of(BusinessDate.Of(2026, 12, 5), BusinessDate.Of(2027, 1, 4));

    private static BusinessDate Day(string text)
    {
        var day = DateOnly.ParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return BusinessDate.Of(day.Year, day.Month, day.Day);
    }

    private static bool Comes(string unusedSince, int? period, params string[] uses) => DormancyInARun.Comes(Day(unusedSince), uses.Select(Day), period, Dates);

    [TestCase("2025-03-11", true, TestName = "An_account_that_was_due_before_the_run_becomes_dormant_in_its_first_close")]
    [TestCase("2026-01-04", true, TestName = "An_account_whose_dormancy_date_is_the_last_date_becomes_dormant")]
    [TestCase("2026-01-05", false, TestName = "An_account_whose_dormancy_date_is_the_day_after_the_run_does_not")]
    public void An_account_that_nobody_used_in_the_run(string unusedSince, bool comes) => Assert.That(Comes(unusedSince, 365), Is.EqualTo(comes));

    [Test]
    public void A_product_with_no_dormancy_period_makes_none_dormant() => Assert.That(Comes("2020-01-01", null), Is.False);

    /// <summary>Unused since 2025-12-20, so its dormancy date is 2026-12-20. A use on that date comes before the close of it.</summary>
    [TestCase("2026-12-19", false)]
    [TestCase("2026-12-20", false)]
    [TestCase("2026-12-21", true)]
    public void A_use_up_to_the_dormancy_date_puts_it_off_and_a_later_one_does_not(string use, bool comes) => Assert.That(Comes("2025-12-20", 365, use), Is.EqualTo(comes));

    /// <summary>The first close of the run is that of 2026-12-06. Its dormancy date had passed in the legacy bank, which tracks none.</summary>
    [TestCase("2026-12-06", false)]
    [TestCase("2026-12-07", true)]
    public void A_use_on_the_first_date_puts_it_off_though_the_account_was_due_before(string use, bool comes) => Assert.That(Comes("2025-03-11", 365, use), Is.EqualTo(comes));

    /// <summary>A period of ten days, which the two uses of the run are further apart than.</summary>
    [Test]
    public void The_days_between_two_uses_count_too()
    {
        Assert.That(Comes("2026-12-05", 10, "2026-12-27", "2026-12-08"), Is.True);
        Assert.That(Comes("2026-12-05", 10, "2026-12-27", "2026-12-08", "2026-12-18"), Is.False);
    }
}
