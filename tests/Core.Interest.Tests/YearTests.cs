using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Eod;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Products;
using MyBank.Primitives;
using static MyBank.Core.Interest.Tests.Support.WholeNumbers;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R38 and PE6 R32: a year of accruals and interest payments, held to a calculation that shares nothing with the code of the bank, and a posting that is dated a year back.</summary>
public sealed class YearTests : InterestFixture
{
    private static readonly BusinessDate From = BusinessDate.Of(2027, 3, 1);
    private static readonly BusinessDate Credited = BusinessDate.Of(2027, 3, 15);
    private static readonly BusinessDate Next = BusinessDate.Of(2028, 3, 1);

    /// <summary>The rates of SNZD: from how many cents each holds, and thousandths of a percent.</summary>
    private static readonly (long From, long Rate)[] Flat = [(0, 3_650)];

    /// <summary>The rates of TNZD.</summary>
    private static readonly (long From, long Rate)[] Tiered = [(0, 1_825), (1_000_000, 3_650), (5_000_000, 5_475)];

    [Test]
    public async Task Every_interest_payment_of_a_year_is_what_the_days_before_it_add_up_to()
    {
        await Start(From);
        var tiered = await Product(TiersOf((0m, 1.825m), (10_000m, 3.65m), (50_000m, 5.475m)));
        var (savings, crossing, small) = (await AccountThatHolds(1940.71m), await AccountThatHolds(9_000m, tiered), await AccountThatHolds(0.50m));

        await CloseByOneRequest(Credited.AddDays(-1));
        await Credit(crossing, 2_500m);
        await CloseByOneRequest(Next.AddDays(-1));

        await Holds(savings, Flat, 194_071, credit: 0, payments: 11);
        await Holds(crossing, Tiered, 900_000, credit: 250_000, payments: 11);

        // It rounds to zero for four months, and is paid when it has come to half a cent.
        await Holds(small, Flat, 50, credit: 0, payments: 2);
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

    /// <summary>Holds what the bank paid an account, and what the account has at the end, to the calculation.</summary>
    private async Task Holds(AccountNumber account, (long From, long Rate)[] tiers, long cents, long credit, int payments)
    {
        var (paid, balance, accrued) = Calculated(tiers, cents, credit);

        Assert.That(paid, Has.Count.EqualTo(payments), "the calculation");
        Assert.That(await PaidTo(account), Is.EqualTo(paid));
        Assert.That((await Kept(account), await AccruedOf(account)), Is.EqualTo((balance / 100m, Text(accrued))));
        var accruals = await AccrualsOf(account);
        Assert.That(accruals.Select(row => row.BusinessDate), Is.EqualTo(Enumerable.Range(0, 366).Select(day => From.AddDays(day))));
    }

    /// <summary>
    /// The year in whole numbers, day by day: money in cents, and interest in hundred-millionths of a dollar. On the first of a month what had accrued is paid when it
    /// comes to half a cent, and then the day earns by the balance with that in it.
    /// </summary>
    private static (List<(BusinessDate Date, string Accrued, decimal Amount)> Paid, long Balance, long Accrued) Calculated((long From, long Rate)[] tiers, long cents, long credit)
    {
        var paid = new List<(BusinessDate Date, string Accrued, decimal Amount)>();
        var accrued = 0L;
        for (var day = From.ToDateOnly(); day < Next.ToDateOnly(); day = day.AddDays(1))
        {
            if (day.Day == 1 && accrued >= HalfACent)
            {
                var amount = Cents(accrued);
                paid.Add((BusinessDate.Of(day.Year, day.Month, day.Day), Text(accrued), amount / 100m));
                cents += amount;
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
}
