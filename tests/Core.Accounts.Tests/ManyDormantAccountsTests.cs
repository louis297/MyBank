using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE5 R22: the operation that makes accounts dormant, on a bank with 10,000 accounts. It says how long it took, and holds no figure of time.</summary>
public sealed class ManyDormantAccountsTests : DormancyFixture
{
    private const int Accounts = 10_000;

    /// <summary>The period is 1 for accounts that were opened on the first business date: on the second, all are due. With 365 none is.</summary>
    [TestCase(1, Accounts)]
    [TestCase(365, 0)]
    public async Task Ten_thousand_accounts_are_looked_at_and_those_that_are_due_made_dormant(int period, int due)
    {
        await InNovember();
        await OpenAccounts(await Product(Nzd, dormancyPeriod: period));
        await RunUpTo(November(1));
        await StartTheClose(November(2));

        var watch = Stopwatch.StartNew();
        var made = await MakeDormant(November(2));
        watch.Stop();

        await TestContext.Out.WriteLineAsync($"Making dormant {due} of {Accounts} accounts took {watch.ElapsedMilliseconds} ms.");
        Assert.That(made, Is.EqualTo(new MakeDormantOutcome.MadeDormant(due)));
        Assert.That(DormancyLog.Entries, Has.Count.EqualTo(22), "twenty pages of 500, one that finds no account after them, and the date");
        await using var context = AccountsStore.Contexts(Database.Core).Create();
        Assert.That(
            (await context.AccountStateChanges.CountAsync(), await context.AccountBalances.CountAsync(row => row.AccountState == AccountState.Dormant)), Is.EqualTo((due, due)));
    }

    /// <summary>Opens the accounts, no more at a time than a few tests would ask for: the other test projects run on the same server.</summary>
    private async Task OpenAccounts(Products.Domain.ProductCode product)
    {
        var customer = await Database.OpenCustomer(clock: Clock);
        await Parallel.ForEachAsync(
            Enumerable.Range(0, Accounts), new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (_, _) => await Database.OpenAccount(product, customer, Clock));
    }
}
