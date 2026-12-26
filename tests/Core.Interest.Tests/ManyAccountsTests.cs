using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R38 and PE7 R14: one close of a bank with 10,000 accounts that earn interest, and the single customer views of its 5,000 customers. PE6 R32: one close with 1,000 back-dated postings.</summary>
public sealed class ManyAccountsTests : InterestFixture
{
    private const int Accounts = 10_000;
    private const int Customers = 5_000;

    [Test]
    public async Task One_close_makes_ten_thousand_accruals_in_twenty_pages_and_five_thousand_customers_are_viewed_in_fifty()
    {
        await Start();
        await OpenAccounts(Accounts, Customers);

        var watch = Stopwatch.StartNew();
        await CloseUpTo(Day(2));
        watch.Stop();

        await TestContext.Out.WriteLineAsync($"One close with {Accounts} accounts that earn interest took {watch.ElapsedMilliseconds} ms.");
        await using var context = InterestStore.Contexts(Database.Core).Create();
        Assert.That(await context.Accruals.CountAsync(row => row.BusinessDate == Day(1)), Is.EqualTo(Accounts));
        Assert.That(await PostingsOf(PostingKind.Accrual), Has.Count.EqualTo(20), "one for each page of 500");

        var (reading, after, pages, totals) = (Database.SingleCustomerViews(), CustomerNumber.Of("C000000"), 0, new List<Money>());
        watch.Restart();
        for (var more = true; more; pages++)
        {
            var page = await reading.ReadAfter(after, CancellationToken.None);
            totals.AddRange(page.Views.Select(view => view.Total));
            (more, after) = (page.More, page.Views[^1].Customer);
        }

        watch.Stop();
        await TestContext.Out.WriteLineAsync($"The single customer views of {Customers} customers with {Accounts} accounts took {watch.ElapsedMilliseconds} ms, in {pages} pages.");
        Assert.That((pages, totals.Count), Is.EqualTo((50, Customers)));
        Assert.That(totals, Is.All.EqualTo(NzdOf(2000.20m)), "two accounts of 1,000.00, each with the interest of a day");
    }

    [Test]
    public async Task One_close_makes_a_thousand_interest_adjustments_in_ten_pages()
    {
        await Start();
        var accounts = await OpenAccounts(1000);
        await CloseUpTo(Day(31));
        await AtOnce(accounts, account => Credit(account, 1000m, valueDate: Day(1)));
        await CloseAsFarAsTheAdjustments(Day(31));

        var watch = Stopwatch.StartNew();
        Assert.That(await Adjust(Day(31)), Is.EqualTo(new AdjustOutcome.Adjusted(1000)));
        watch.Stop();

        await TestContext.Out.WriteLineAsync($"The interest adjustments of 1000 accounts, each with a posting that is dated 30 days back, took {watch.ElapsedMilliseconds} ms.");
        await using var context = InterestStore.Contexts(Database.Core).Create();
        Assert.That(await context.InterestAdjustments.CountAsync(row => row.BusinessDate == Day(31)), Is.EqualTo(1000));
        Assert.That(await context.InterestAdjustmentDays.CountAsync(), Is.EqualTo(30_000));
        var pages = (await PostingsOf(PostingKind.Accrual)).Where(posting => posting.Reference.Value.StartsWith("INT-ADJ-", StringComparison.Ordinal)).ToList();
        Assert.That(pages, Has.Count.EqualTo(10), "one for each page of 100");
        Assert.That(pages.Select(posting => posting.Lines[0].Amount), Is.All.EqualTo(NzdOf(300m)), "30 days of 0.10 for each account");
        await EndTheClose(Day(31));
    }

    /// <summary>Opens accounts that each hold 1,000.00, as many of each customer as of any other.</summary>
    private async Task<IReadOnlyCollection<AccountNumber>> OpenAccounts(int count, int customers = 1)
    {
        var opened = new ConcurrentBag<CustomerNumber>();
        await AtOnce(Enumerable.Range(0, customers), async _ => opened.Add(await Database.OpenCustomer(clock: Clock)));
        var all = opened.ToList();
        var accounts = new ConcurrentBag<AccountNumber>();
        await AtOnce(Enumerable.Range(0, count), async place =>
        {
            var account = await Database.OpenAccount(Snzd, all[place % customers], Clock);
            await Credit(account, 1000m);
            accounts.Add(account);
        });
        return accounts;
    }

    /// <summary>Does something for each, no more at a time than a few tests would ask for: the other test projects run on the same server.</summary>
    private static Task AtOnce<T>(IEnumerable<T> all, Func<T, Task> what) =>
        Parallel.ForEachAsync(all, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (one, _) => await what(one));
}
