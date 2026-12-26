using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Eod;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Products;
using MyBank.Primitives;
using static MyBank.Core.Interest.Tests.Support.WholeNumbers;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R38, PE6 R32 and PE4 R30: a year of accruals, interest payments and withholdings, held to a calculation that shares nothing with the code of the bank, and a posting that is dated a year back.</summary>
public sealed class YearTests : InterestFixture
{
    private static readonly BusinessDate From = BusinessDate.Of(2027, 3, 1);
    private static readonly BusinessDate Credited = BusinessDate.Of(2027, 3, 15);
    private static readonly BusinessDate Next = BusinessDate.Of(2028, 3, 1);

    /// <summary>The day from which the first customer has chosen another tax rate.</summary>
    private static readonly BusinessDate Chosen = BusinessDate.Of(2027, 9, 17);

    /// <summary>The rates of SNZD: from how many cents each holds, and thousandths of a percent.</summary>
    private static readonly (long From, long Rate)[] Flat = [(0, 3_650)];

    /// <summary>The rates of TNZD.</summary>
    private static readonly (long From, long Rate)[] Tiered = [(0, 1_825), (1_000_000, 3_650), (5_000_000, 5_475)];

    [Test]
    public async Task Every_interest_payment_of_a_year_is_what_the_days_before_it_add_up_to()
    {
        await Start(From);
        var tiered = await Product(TiersOf((0m, 1.825m), (10_000m, 3.65m), (50_000m, 5.475m)));
        var customer = await CustomerWith(Given("49091850", 17.5m));
        var (savings, crossing, small) = (
            await AccountOf(customer, 1940.71m), await AccountOf(await CustomerWithNoTaxData(), 9_000m, tiered),
            await AccountOf(await CustomerWith(Given("35901981", exempt: true), CustomerKind.Organisation), 0.50m));

        await CloseByOneRequest(Credited.AddDays(-1));
        await Credit(crossing, 2_500m);
        Assert.That(await SetTaxData(customer, Chosen, Given("49091850", 33m)), Is.InstanceOf<SetTaxDataOutcome.Set>());
        await CloseByOneRequest(Next.AddDays(-1));

        var paid = new[]
        {
            await Holds(savings, Flat, 194_071, credit: 0, payments: 11, date => date < Chosen ? new(1, "chosenRate", 1_750) : new(2, "chosenRate", 3_300)),
            await Holds(crossing, Tiered, 900_000, credit: 250_000, payments: 11, _ => new(null, "noTaxNumber", 4_500)),

            // It rounds to zero for four months, and is paid when it has come to half a cent.
            await Holds(small, Flat, 50, credit: 0, payments: 2, _ => new(1, "exempt", null)),
        }.SelectMany(its => its).ToList();
        Assert.That(paid.Where(its => its.Date >= Chosen && its.How.Rate == 3_300), Has.Exactly(5).Items, "from the interest payment after the change");

        for (var month = From.ToDateOnly(); month < Next.ToDateOnly(); month = month.AddMonths(1))
        {
            await Reports($"{month:yyyy-MM}", $"{month:yyyy-MM}", paid.Where(its => its.Date.ToDateOnly() is var date && date.Year == month.Year && date.Month == month.Month));
        }

        await Reports("2027-03", "2028-02", paid);
    }

    [Test]
    public async Task A_posting_that_is_dated_a_year_back_adjusts_each_of_366_days()
    {
        await Start();
        var (account, booked) = (await AccountThatHolds(1000m), BusinessDate.Of(2027, 11, 2));
        await CloseByOneRequest(booked.AddDays(-1));
        await Credit(account, 1000m, valueDate: First);
        await CloseAsFarAsTheAdjustments(booked);

        var watch = Stopwatch.StartNew();
        Assert.That(await Adjust(booked), Is.EqualTo(new AdjustOutcome.Adjusted(1)));
        watch.Stop();

        await TestContext.Out.WriteLineAsync($"The interest adjustment of one account with a posting that is dated 366 days back took {watch.ElapsedMilliseconds} ms.");
        var adjustment = (await AdjustmentsOf(account)).Single();
        Assert.That((adjustment.BusinessDate, adjustment.FirstValueDate, adjustment.Amount), Is.EqualTo((booked, First, Unrounded(36.6m))));
        var days = await AdjustedDaysOf(account, booked);
        Assert.That(days.Select(day => day.Day), Is.EqualTo(Enumerable.Range(0, 366).Select(day => First.AddDays(day))));
        Assert.That(days.Select(day => (day.After - day.Before, day.Amount)), Is.All.EqualTo((1000m, "0.10000000")));
        await EndTheClose(booked);
    }

    /// <summary>Closes every business date up to one by one request of an operator, and one tick of EOD, as the hosts compose both (PE3 R17).</summary>
    private async Task CloseByOneRequest(BusinessDate last)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Core"] = Database.Core, ["Bank:TimeZone"] = "Pacific/Auckland" })
            .Build();
        await using var bank = new ServiceCollection()
            .AddLogging()
            .AddMetrics()
            .AddSingleton<TimeProvider>(Clock)
            .AddLedger(configuration)
            .AddLedgerOperatorUseCases()
            .AddProducts(configuration)
            .AddAccounts(configuration)
            .AddBooksProving()
            .AddInterest(configuration)
            .AddEod(configuration)
            .AddEodWork(configuration)
            .BuildServiceProvider();
        Assert.That(await bank.GetRequiredService<CloseRequesting>().Request(last, "local", CancellationToken.None), Is.InstanceOf<RequestCloseOutcome.Recorded>());

        await bank.GetRequiredService<EodTick>().Run(CancellationToken.None, CancellationToken.None);

        Assert.That(await Today(), Is.EqualTo(last.AddDays(1)));
    }

    /// <summary>Holds the tax report of these months to the interest payments that the calculation has in them.</summary>
    private async Task Reports(string first, string last, IEnumerable<Paid> paid)
    {
        var (its, report) = (paid.ToList(), await ReportOf(first, last));
        Assert.That(
            (report.Interest.Amount, report.TaxWithheld.Amount, report.ExemptInterest.Amount, report.InterestPayments),
            Is.EqualTo((its.Where(one => one.How.Rate is not null).Sum(one => one.Cents) / 100m, its.Sum(one => one.Tax) / 100m, its.Where(one => one.How.Rate is null).Sum(one => one.Cents) / 100m, its.Count)),
            $"{first} to {last}");
        Assert.That((report.PeriodClosed, report.Agrees), Is.EqualTo((true, true)), $"{first} to {last}");
    }

    /// <summary>Holds what the bank paid an account and withheld, and what the account has at the end, to the calculation, and gives the interest payments of that.</summary>
    private async Task<IReadOnlyList<Paid>> Holds(AccountNumber account, (long From, long Rate)[] tiers, long cents, long credit, int payments, Func<BusinessDate, Taxed> taxedOn)
    {
        var (paid, balance, accrued) = Calculated(tiers, cents, credit, taxedOn);

        Assert.That(paid, Has.Count.EqualTo(payments), "the calculation");
        Assert.That(await PaidTo(account), Is.EqualTo(paid.Select(its => (its.Date, its.Accrued, its.Cents / 100m))));
        Assert.That(await WithheldFrom(account), Is.EqualTo(paid.Select(its => (its.How.Record, its.How.Treatment, its.How.Rate / 100m, its.Tax / 100m))));
        Assert.That((await Kept(account), await AccruedOf(account)), Is.EqualTo((balance / 100m, Text(accrued))));
        var accruals = await AccrualsOf(account);
        Assert.That(accruals.Select(row => row.BusinessDate), Is.EqualTo(Enumerable.Range(0, 366).Select(day => From.AddDays(day))));
        return paid;
    }

    /// <summary>
    /// The year in whole numbers, day by day: money in cents, and interest in hundred-millionths of a dollar. On the first of a month what had accrued is paid when it
    /// comes to half a cent, the tax of it is taken off, and then the day earns by the balance with what is left in it.
    /// </summary>
    private static (List<Paid> Paid, long Balance, long Accrued) Calculated((long From, long Rate)[] tiers, long cents, long credit, Func<BusinessDate, Taxed> taxedOn)
    {
        var paid = new List<Paid>();
        var accrued = 0L;
        for (var day = From.ToDateOnly(); day < Next.ToDateOnly(); day = day.AddDays(1))
        {
            if (day.Day == 1 && accrued >= HalfACent)
            {
                var (date, amount) = (BusinessDate.FromDateOnly(day), Cents(accrued));
                var how = taxedOn(date);
                var tax = TaxOf(amount, how.Rate ?? 0);
                paid.Add(new Paid(date, Text(accrued), amount, how, tax));
                cents += amount - tax;
                accrued = 0;
            }

            if (day == Credited.ToDateOnly())
            {
                cents += credit;
            }

            accrued += OfADay(tiers, cents, days: 1, ofAYear: 365);
        }

        return (paid, cents, accrued);
    }

    /// <summary>How the test says that a customer is taxed on a date: by which tax data record, how, and at how many hundredths of a percent.</summary>
    private sealed record Taxed(int? Record, string Treatment, long? Rate);

    /// <summary>An interest payment of the calculation, in cents.</summary>
    private sealed record Paid(BusinessDate Date, string Accrued, long Cents, Taxed How, long Tax);
}
