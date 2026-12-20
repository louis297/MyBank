using System.Globalization;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG4 R10: when interest is due, and which accounts are posted.</summary>
public sealed class InterestTests
{
    private static DateOnly Date(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    [TestCase("2026-11-01")]
    [TestCase("2026-12-01")]
    [TestCase("2027-01-01")]
    public void Interest_is_due_on_the_first_day_of_a_month(string date) => Assert.That(Interest.IsDue(Date(date)), Is.True);

    [TestCase("2026-11-02")]
    [TestCase("2026-11-30")]
    [TestCase("2026-12-31")]
    public void Interest_is_not_due_on_another_day(string date) => Assert.That(Interest.IsDue(Date(date)), Is.False);

    [Test]
    public void An_active_account_activated_before_the_date_is_posted() =>
        Assert.That(new ListedAccount(7, true, Date("2026-11-01")).IsPosted(Date("2026-12-01")), Is.True);

    [Test]
    public void An_account_activated_on_the_date_is_not_posted() =>
        Assert.That(new ListedAccount(7, true, Date("2026-12-01")).IsPosted(Date("2026-12-01")), Is.False);

    [Test]
    public void An_account_that_is_not_active_is_not_posted() =>
        Assert.That(new ListedAccount(7, false, Date("2026-11-01")).IsPosted(Date("2026-12-01")), Is.False);

    [Test]
    public void An_account_never_activated_is_not_posted() =>
        Assert.That(new ListedAccount(7, false, null).IsPosted(Date("2026-12-01")), Is.False);
}
