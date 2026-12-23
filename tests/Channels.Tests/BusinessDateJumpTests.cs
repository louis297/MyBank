using System.Globalization;
using MyBank.Channels.Domain;
using MyBank.Primitives;

namespace MyBank.Channels.Tests;

/// <summary>CH10 R31: which business dates of the backend the bank takes as right, and which are a jump.</summary>
public class BusinessDateJumpTests
{
    [TestCase("", "2026-12-06", 5, null)]
    [TestCase("2026-12-06", "2026-12-06", 5, null)]
    [TestCase("2026-12-06", "2026-12-07", 5, null)]
    [TestCase("2026-12-06", "2026-12-11", 5, null)]
    [TestCase("2026-12-06", "2026-12-12", 5, "2026-12-06")]
    [TestCase("2026-12-06 2027-01-01", "2026-12-09", 5, null)]
    [TestCase("2026-12-06 2027-01-01", "2026-11-01", 5, null)]
    [TestCase("2026-12-06 2027-01-01", "2027-01-07", 5, "2027-01-01")]
    [TestCase("2027-01-01 2026-12-06", "2027-01-07", 5, "2027-01-01")]
    [TestCase("2026-12-06", "2026-12-07", 1, null)]
    [TestCase("2026-12-06", "2026-12-08", 1, "2026-12-06")]
    public void A_date_is_a_jump_when_it_is_past_the_limit_after_the_latest_accepted_date_before_it(string accepted, string given, int limit, string? from)
    {
        var dates = accepted.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Date);

        Assert.That(BusinessDateJump.From(dates, Date(given), limit)?.ToString(), Is.EqualTo(from));
    }

    private static BusinessDate Date(string text) => BusinessDate.FromDateOnly(DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture));
}
