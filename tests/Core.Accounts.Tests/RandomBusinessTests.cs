using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests;

/// <summary>
/// CL6 R19 and step 12 of the closing demo: thousands of requests that are drawn from a seed, over eleven business dates and in two
/// currencies, and then the proof that the books agree with each other and with the figures of the test.
/// </summary>
public sealed class RandomBusinessTests : RandomBusinessFixture
{
    private const ulong Seed = 20270301;

    [Test]
    public async Task After_thousands_of_random_requests_the_books_agree()
    {
        var its = await DoBusiness(Seed, 3000);

        Assert.That(its.Date, Is.EqualTo(Day(11)), its.At);
        await EachReadsAsTheFiguresSay(its);
        Assert.That(await LedgerBooks.Problems(Database), Is.Empty, its.At);
        Assert.That(await SubledgerBooks.Problems(Database), Is.Empty, its.At);
        Assert.That(await BusinessDateHistory.Problems(Database), Is.Empty, its.At);
        Assert.That(await EodRuns.Problems(Database), Is.Empty, its.At);
        Assert.That(await InterestBooks.Problems(Database), Is.Empty, its.At);
        await TheTwoProofsHold(its);
        TheBusinessHeldEnough(its);
    }

    /// <summary>What a failure needs: the same seed sends the same requests, and they are answered the same.</summary>
    [Test]
    public async Task One_seed_gives_the_same_business_twice()
    {
        var once = await DoBusiness(Seed, 200);
        await using var first = Database;

        var again = await DoBusiness(Seed, 200);

        Assert.That(again.Told, Has.Count.GreaterThan(200).And.EqualTo(once.Told), again.At);
    }

    private async Task EachReadsAsTheFiguresSay(Business its)
    {
        foreach (var (number, own) in its.Figures.Accounts)
        {
            var read = (await ReadAccount(number))!.Balance;
            Assert.That((read.Kept, read.OnHold, read.State, read.Freeze?.Id), Is.EqualTo((own.Balance, own.OnHold, own.State, own.Freeze)), $"{its.At}: {number}");
        }

        var ledger = LedgerStore.Contexts(Database.Core);
        var balances = new GlAccountBalances(ledger, Chart, new BusinessDateReading(ledger, Calendar, Clock));
        foreach (var (number, own) in its.Figures.GlAccounts)
        {
            var read = (GlAccountBalanceAnswer.Found)await balances.AsTheBooksStand(number, CancellationToken.None);
            Assert.That((read.Debits, read.Credits), Is.EqualTo(own), $"{its.At}: {number}");
        }
    }

    private async Task TheTwoProofsHold(Business its)
    {
        var now = await new TrialBalanceReading(Transactions()).AsTheBooksStand(CancellationToken.None);
        Assert.That(now.Currencies.Select(currency => (currency.Currency, currency.IsBalanced)), Is.EqualTo(new[] { (Nzd, true), (Usd, true) }), its.At);
        Assert.That(
            now.Currencies.SelectMany(currency => currency.Rows).Select(row => (row.Number, (row.Debits, row.Credits))),
            Is.EquivalentTo(its.Figures.GlAccounts.Select(own => (own.Key, own.Value))),
            its.At);

        Assert.That(its.Closed, Has.Count.EqualTo(10), its.At);
        foreach (var (date, text) in its.Closed)
        {
            Assert.That(await AtTheCloseOf(date), Is.EqualTo(text), $"{its.At}: the trial balance of {date}");
        }

        var comparison = await Compare();
        Assert.That(comparison.GlAccounts.Select(its => (its.GlAccount, its.Agrees)), Is.EqualTo(Liabilities.Select(number => (number, true))), its.At);
        Assert.That((comparison.Agrees, comparison.DifferingAccounts), Is.EqualTo((true, 0)), its.At);
        Assert.That((await Recorded(Prove())).Found.Books, Is.EqualTo(ProvedBooks.Agree), its.At);
    }

    /// <summary>A seed that makes too little of a kind proves too little.</summary>
    private static void TheBusinessHeldEnough(Business its)
    {
        var held = $"{its.At}: {its.Posted.Count} postings, {its.Reversals} reversals, {its.BackDated} back-dated, {its.Holds} holds, {its.ClosedAccounts} closed accounts, {its.Refusals} refusals";
        TestContext.Out.WriteLine(held);
        Assert.Multiple(() =>
        {
            Assert.That(its.Posted, Has.Count.GreaterThanOrEqualTo(1000), held);
            Assert.That(its.Reversals, Is.GreaterThanOrEqualTo(50), held);
            Assert.That(its.BackDated, Is.GreaterThanOrEqualTo(100), held);
            Assert.That(its.Holds, Is.GreaterThanOrEqualTo(20), held);
            Assert.That(its.ClosedAccounts, Is.GreaterThanOrEqualTo(3), held);
            Assert.That(its.Refusals, Is.GreaterThanOrEqualTo(100), held);
        });
    }
}
