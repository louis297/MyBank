using System.Text.Json;
using MyBank.FineractStandIn.Tests.Support;

namespace MyBank.FineractStandIn.Tests;

/// <summary>MG4 R30: what the stand-in holds and answers for an extract, beyond the canned responses.</summary>
public sealed class WhatItHoldsForAnExtractTests
{
    private static readonly DateOnly Today = new(2026, 12, 5);

    [Test]
    public async Task An_account_on_a_product_with_its_accounting_has_two_entries_for_each_transaction_that_moves_money()
    {
        await using var bank = await StandIn.Start();
        bank.BusinessDate = Today;
        using var call = new Caller(bank);
        var account = bank.AddAccount("99-0001-0000010-000", Product(bank));
        var deposit = account.Deposit(100m);
        account.Hold(10m);
        account.PostInterest(2m);
        account.WithholdTax(0.35m);
        account.Undo(deposit);

        Assert.That(await Total(call, "/journalentries?limit=1"), Is.EqualTo(8));
        Assert.That(await Total(call, OfAccount(1)), Is.EqualTo(2), "settlement");
        Assert.That(await Total(call, OfAccount(3)), Is.EqualTo(4), "customer deposits");
        Assert.That(await Total(call, OfAccount(4)), Is.EqualTo(1), "tax payable");
        Assert.That(await Total(call, OfAccount(7)), Is.EqualTo(1), "interest expense");
    }

    [Test]
    public async Task An_account_on_a_product_with_a_control_account_alone_has_one()
    {
        await using var bank = await StandIn.Start();
        bank.BusinessDate = Today;
        using var call = new Caller(bank);
        bank.AddAccount("99-0001-0000010-000", bank.AddProduct("CNZD", "NZD", 2, 3)).Deposit(100m);

        Assert.That(await Total(call, "/journalentries?limit=1"), Is.EqualTo(1));
    }

    [Test]
    public async Task An_entry_has_no_computed_balance_until_the_job_has_run_since_it_was_made()
    {
        await using var bank = await StandIn.Start();
        bank.BusinessDate = Today;
        using var call = new Caller(bank);
        var account = bank.AddAccount("99-0001-0000010-000", Product(bank));
        account.Deposit(100m);
        bank.RunJob();
        Assert.That(await Latest(call, 3), Is.EqualTo("100.000000 true"));

        account.Withdraw(30m);

        Assert.That(await Latest(call, 3), Is.EqualTo("0.000000 false"));
        bank.RunJob();
        Assert.That(await Latest(call, 3), Is.EqualTo("70.000000 true"));
        Assert.That(await Latest(call, 1), Is.EqualTo("70.000000 true"), "on the side of the GL account's type");
    }

    [Test]
    public async Task The_search_counts_pages_and_the_lists_count_entries()
    {
        await using var bank = await StandIn.Start();
        bank.BusinessDate = Today;
        using var call = new Caller(bank);
        var account = bank.AddAccount("99-0001-0000010-000", Product(bank));
        bank.AddAccount("99-0001-0000029-000", 1);
        bank.AddAccount("99-0001-0000037-000", 1);
        for (var amount = 1; amount <= 5; amount++)
        {
            account.Deposit(amount);
        }

        Assert.That(await Ids(call, "/savingsaccounts/1/transactions/search?offset=1&limit=2&orderBy=id&sortOrder=ASC", "content"), Is.EqualTo(new[] { 3, 4 }));
        Assert.That(await Ids(call, "/savingsaccounts?offset=1&limit=2&orderBy=id&sortOrder=ASC", "pageItems"), Is.EqualTo(new[] { 2, 3 }));
    }

    [Test]
    public async Task A_transaction_that_was_undone_shows_a_running_balance_of_zero_and_the_next_one_goes_on_without_it()
    {
        await using var bank = await StandIn.Start();
        bank.BusinessDate = Today;
        using var call = new Caller(bank);
        var account = bank.AddAccount("99-0001-0000010-000", Product(bank));
        account.Deposit(100m);
        account.Undo(account.Withdraw(30m));
        account.Deposit(1m);

        var found = (await call.Get("/savingsaccounts/1/transactions/search?offset=0&limit=200&orderBy=id&sortOrder=ASC")).GetProperty("content");

        Assert.That(found.EnumerateArray().Select(transaction => transaction.GetProperty("runningBalance").GetRawText()), Is.EqualTo(new[] { "100.000000", "0.000000", "101.000000" }));
    }

    private static long Product(StandIn bank)
    {
        var (accounting, taxPayable) = bank.AddChart("NZD");
        return bank.AddProduct(
            "SNZD", "Savings account (NZD)", "NZD", 3.65m, accounting,
            bank.AddTaxGroup("Withholding tax (NZD)", new StandInTaxComponent("Withholding tax 17.5% (NZD)", 17.5m, taxPayable, new DateOnly(2009, 1, 1))));
    }

    private static string OfAccount(int glAccount) => $"/journalentries?glAccountId={glAccount}&toDate=2026-12-05&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=entry_date&sortOrder=DESC";

    private static async Task<int> Total(Caller call, string path) => (await call.Get(path)).GetProperty("totalFilteredRecords").GetInt32();

    private static async Task<string> Latest(Caller call, int glAccount)
    {
        var page = await call.Get(
            $"/journalentries?glAccountId={glAccount}&fromDate=2026-12-05&toDate=2026-12-05&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=id&sortOrder=DESC&runningBalance=true");
        var entry = page.GetProperty("pageItems")[0];
        return $"{entry.GetProperty("organizationRunningBalance").GetRawText()} {entry.GetProperty("runningBalanceComputed").GetRawText()}";
    }

    private static async Task<IEnumerable<int>> Ids(Caller call, string path, string entries) =>
        (await call.Get(path)).GetProperty(entries).EnumerateArray().Select(entry => entry.GetProperty("id").GetInt32());
}
