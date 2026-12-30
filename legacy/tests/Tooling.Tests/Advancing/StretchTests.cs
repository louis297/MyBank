namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG4 R17, MG6 R4: the stretch of a bank.</summary>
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

    [Test]
    public void Without_a_last_business_date_a_stretch_ends_on_the_34th_day_after_the_first()
    {
        Assert.That(Stretch.Of(BankInput.Default), Is.EqualTo(Stretch.Default));
        Assert.That(Stretch.Of(BankInput.Migration), Is.EqualTo(Stretch.Default));

        var other = Stretch.Of(BankInput.Create(1, new DateOnly(2026, 1, 1), 5)!)!;
        Assert.That((other.First, other.Last), Is.EqualTo((new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 4))));
    }

    [TestCase("2026-10-31", false)]
    [TestCase("2026-11-01", true)]
    [TestCase("2027-12-05", true)]
    [TestCase("2027-12-06", false)]
    public void The_last_business_date_is_from_the_first_to_399_days_after_it(string text, bool exists)
    {
        var last = DateOnly.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        var stretch = Stretch.Of(BankInput.Default, last);

        Assert.That(stretch?.Last, Is.EqualTo(exists ? last : (DateOnly?)null));
    }
}
