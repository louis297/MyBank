using System.Globalization;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;
using DormancyPeriod = MyBank.Core.Products.Domain.DormancyPeriod;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE5 R6, R9 and R12, with no database: the dormancy date, when an account is due, and what the change of state says that EOD makes.</summary>
public sealed class DormancyTests
{
    private static readonly BusinessDate DormancyDate = BusinessDate.Of(2027, 11, 1);

    /// <summary>The table "The dormancy date, by hand" of PE5.</summary>
    [TestCase("2026-11-01", 365, "2027-11-01")]
    [TestCase("2027-11-01", 365, "2028-10-31")]
    [TestCase("2026-11-20", 365, "2027-11-20")]
    [TestCase("2027-11-02", 365, "2028-11-01")]
    [TestCase("2027-01-31", 30, "2027-03-02")]
    [TestCase("2028-01-31", 30, "2028-03-01")]
    [TestCase("2026-11-01", 1, "2026-11-02")]
    [TestCase("2026-11-01", 9999, "2054-03-18")]
    [TestCase("2026-11-01", null, null)]
    public void The_dormancy_date_is_so_many_business_dates_after_the_one_since_which_the_account_is_unused(string unusedSince, int? period, string? expected) =>
        Assert.That(
            Dormancy.DateOf(Date(unusedSince), period is { } days ? DormancyPeriod.Of(days) : null),
            Is.EqualTo(expected is null ? (BusinessDate?)null : Date(expected)));

    [TestCase("2027-10-31", false)]
    [TestCase("2027-11-01", true)]
    [TestCase("2027-11-02", true)]
    [TestCase("2030-01-01", true)]
    public void An_open_account_is_due_from_its_dormancy_date_on(string on, bool due) =>
        Assert.That(Dormancy.IsDue(AccountState.Open, DormancyDate, Date(on)), Is.EqualTo(due));

    [Test]
    public void An_account_that_is_not_open_or_has_no_dormancy_date_is_never_due(
        [Values("2027-10-31", "2027-11-01", "2027-11-02", "2030-01-01")] string on) =>
        Assert.That(
            new[]
            {
                Dormancy.IsDue(AccountState.Dormant, DormancyDate, Date(on)), Dormancy.IsDue(AccountState.Closed, DormancyDate, Date(on)),
                Dormancy.IsDue(AccountState.Open, null, Date(on)),
            },
            Is.All.False);

    [Test]
    public void The_request_id_of_EODs_change_names_the_date_and_the_account()
    {
        Assert.That(Dormancy.RequestOf(DormancyDate, AccountId.Of(17)), Is.EqualTo(RequestId.Of("EOD-DOR-2027-11-01-17")));
        Assert.That(Dormancy.RequestOf(DormancyDate, AccountId.Of(9_999_999_999_999_999)).Value, Is.EqualTo("EOD-DOR-2027-11-01-9999999999999999").And.Length.EqualTo(35));
        Assert.That(() => Dormancy.RequestOf(DormancyDate, AccountId.Of(10_000_000_000_000_000)), Throws.ArgumentException);
    }

    /// <summary>Under each culture: of the last two, one has another calendar and one writes other digits.</summary>
    [TestCase("en-NZ")]
    [TestCase("th-TH")]
    [TestCase("ar-SA")]
    public void The_stated_reason_of_EODs_change_names_the_date_and_the_period(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            Assert.That(
                Dormancy.ReasonOf(BusinessDate.Of(2026, 11, 1), DormancyPeriod.Of(365)), Is.EqualTo(StatedReason.Of("Unused since 2026-11-01, for 365 business dates.")));
            Assert.That(Dormancy.RequestOf(DormancyDate, AccountId.Of(17)), Is.EqualTo(RequestId.Of("EOD-DOR-2027-11-01-17")));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [TestCase("EOD-DOR-2027-11-01-17", true)]
    [TestCase("EOD-PROOF-2027-11-01", true)]
    [TestCase("eod-1", false)]
    [TestCase("2026-EOD-1", false)]
    [TestCase("EOD", false)]
    public void A_request_id_is_EODs_by_how_it_begins(string text, bool ofEod) => Assert.That(RequestId.Of(text).IsOfEod, Is.EqualTo(ofEod));

    private static BusinessDate Date(string text) => BusinessDate.FromDateOnly(DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture));
}
