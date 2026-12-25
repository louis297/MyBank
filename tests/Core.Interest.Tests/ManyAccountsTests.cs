using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Testing;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R38: one close of a bank with 10,000 accounts that earn interest.</summary>
public sealed class ManyAccountsTests : InterestFixture
{
    private const int Accounts = 10_000;

    [Test]
    public async Task One_close_makes_ten_thousand_accruals_in_twenty_pages()
    {
        await Start();
        var customer = await Database.OpenCustomer(clock: Clock);

        // No more at a time than a few tests would ask for: the other test projects run on the same server.
        await Parallel.ForEachAsync(
            Enumerable.Range(0, Accounts),
            new ParallelOptions { MaxDegreeOfParallelism = 4 },
            async (_, _) => await Credit(await Database.OpenAccount(Snzd, customer, Clock), 1000m));

        var watch = Stopwatch.StartNew();
        await CloseUpTo(Day(2));
        watch.Stop();

        await TestContext.Out.WriteLineAsync($"One close with {Accounts} accounts that earn interest took {watch.ElapsedMilliseconds} ms.");
        await using var context = InterestStore.Contexts(Database.Core).Create();
        Assert.That(await context.Accruals.CountAsync(row => row.BusinessDate == Day(1)), Is.EqualTo(Accounts));
        Assert.That(await PostingsOf(PostingKind.Accrual), Has.Count.EqualTo(20), "one for each page of 500");
    }
}
