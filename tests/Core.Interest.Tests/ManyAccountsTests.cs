using System.Diagnostics;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Accruals;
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
        await Parallel.ForEachAsync(
            Enumerable.Range(0, Accounts),
            new ParallelOptions { MaxDegreeOfParallelism = 8 },
            async (_, _) => await Credit(await Database.OpenAccount(Snzd, customer, Clock), 1000m));
        await StartTheClose(Day(1));

        var watch = Stopwatch.StartNew();
        var outcome = await Accrue(Day(1));
        watch.Stop();

        await TestContext.Out.WriteLineAsync($"The accrual step of {Accounts} accounts took {watch.ElapsedMilliseconds} ms.");
        Assert.That(outcome, Is.EqualTo(new AccrueOutcome.Accrued(Accounts)));
        Assert.That(await PostingsOf(PostingKind.Accrual), Has.Count.EqualTo(20), "one for each page of 500");
    }
}
