namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG4 R17: the stretch of the default bank.</summary>
public sealed class StretchTests
{
    [Test]
    public void The_stretch_has_35_business_dates_from_the_first_of_November_to_the_fifth_of_December_each_day_once()
    {
        var dates = Stretch.Default.Dates.ToList();

        Assert.That(dates, Has.Count.EqualTo(35));
        Assert.That(dates[0], Is.EqualTo(new DateOnly(2026, 11, 1)));
        Assert.That(dates[^1], Is.EqualTo(new DateOnly(2026, 12, 5)));
        for (var i = 1; i < dates.Count; i++)
        {
            Assert.That(dates[i], Is.EqualTo(dates[i - 1].AddDays(1)));
        }

        Assert.That(Stretch.Default.First, Is.EqualTo(BankInput.Default.FirstBusinessDate));
        Assert.That(Stretch.Default.Last, Is.EqualTo(new DateOnly(2026, 12, 5)));
    }
}
