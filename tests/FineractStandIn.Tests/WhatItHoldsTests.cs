using MyBank.FineractStandIn.Tests.Support;

namespace MyBank.FineractStandIn.Tests;

/// <summary>CH9 R31 and R32: each row of the table "The stand-in".</summary>
public sealed class WhatItHoldsTests
{
    private static readonly DateOnly November5 = new(2026, 11, 5);

    [Test]
    public async Task An_account_is_found_by_its_account_number_with_a_balance_of_zero_and_another_number_is_the_refusal()
    {
        await using var bank = await Bank.Open();

        var account = await bank.Call.Account(Bank.Number);
        var (status, refusal) = await bank.Call.Send("/savingsaccounts/external-id/99-0001-0099999-000");

        Assert.That(account.GetProperty("id").GetInt64(), Is.EqualTo(bank.Account.Id));
        Assert.That(account.GetProperty("savingsProductId").GetInt64(), Is.EqualTo(bank.Product));
        Assert.That(account.GetProperty("currency").GetProperty("code").GetString(), Is.EqualTo("NZD"));
        Assert.That(account.GetProperty("summary").GetProperty("accountBalance").GetRawText(), Is.EqualTo("0.000000"));
        Assert.That(status, Is.EqualTo(404));
        Assert.That(refusal.GetProperty("userMessageGlobalisationCode").GetString(), Is.EqualTo("error.msg.resource.not.found"));
    }

    [Test]
    public async Task A_product_names_its_control_account_and_one_with_no_accounting_names_none()
    {
        await using var bank = await Bank.Open();
        var bare = bank.StandIn.AddProduct("BARE", "NZD", 2, controlAccountId: null);

        var product = await bank.Call.Get($"/savingsproducts/{bank.Product}");
        var without = await bank.Call.Get($"/savingsproducts/{bare}");

        Assert.That(product.GetProperty("accountingMappings").GetProperty("savingsControlAccount").GetProperty("id").GetInt64(), Is.EqualTo(3));
        Assert.That(without.TryGetProperty("accountingMappings", out _), Is.False);
    }

    [Test]
    public async Task Deposit_withdrawal_interest_and_tax_each_have_one_entry_on_their_side_and_move_the_balance()
    {
        await using var bank = await Bank.Open();
        var account = bank.Account;

        account.Deposit(100m, November5);
        account.Withdraw(30m);
        account.PostInterest(1.50m, new DateOnly(2026, 12, 1));
        account.WithholdTax(0.26m, new DateOnly(2026, 12, 1));

        Assert.That(await bank.Call.Journal(account), Is.EqualTo(new[]
        {
            "1 S1 CREDIT 100.000000 [2026,11,5] [2026,12,6] deposit",
            "2 S2 DEBIT 30.000000 [2026,12,6] [2026,12,6] withdrawal",
            "3 S3 CREDIT 1.500000 [2026,12,1] [2026,12,6] interestPosting",
            "4 S4 DEBIT 0.260000 [2026,12,1] [2026,12,6] withholdTax",
        }));
        Assert.That(await bank.Call.Balance(account), Is.EqualTo("71.240000"));
    }

    [Test]
    public async Task An_interest_posting_of_zero_is_a_transaction_with_no_entry()
    {
        await using var bank = await Bank.Open();

        bank.Account.PostInterest(0m);
        bank.Account.Deposit(5m);

        Assert.That(bank.Account.Transactions.Select(tx => (tx.Id, tx.Kind)), Is.EqualTo(new[] { (1L, TransactionKind.InterestPosting), (2L, TransactionKind.Deposit) }));
        Assert.That(await bank.Call.Journal(bank.Account), Is.EqualTo(new[] { "1 S2 CREDIT 5.000000 [2026,12,6] [2026,12,6] deposit" }));
    }

    [Test]
    public async Task A_hold_and_its_release_are_transactions_with_no_entry_and_move_the_available_balance_alone()
    {
        await using var bank = await Bank.Open();
        bank.Account.Deposit(21m);

        var hold = bank.Account.Hold(5m);
        var held = (await bank.Call.Account(Bank.Number)).GetProperty("summary");
        bank.Account.Release(hold);
        var released = (await bank.Call.Account(Bank.Number)).GetProperty("summary");

        Assert.That((held.GetProperty("accountBalance").GetRawText(), held.GetProperty("availableBalance").GetRawText()), Is.EqualTo(("21.000000", "16.000000")));
        Assert.That((released.GetProperty("accountBalance").GetRawText(), released.GetProperty("availableBalance").GetRawText()), Is.EqualTo(("21.000000", "21.000000")));
        Assert.That(bank.Account.Transactions.Select(tx => tx.Kind), Is.EqualTo(new[] { TransactionKind.Deposit, TransactionKind.OnHold, TransactionKind.Release }));
        Assert.That(await bank.Call.Journal(bank.Account), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task An_undo_marks_the_transaction_adds_one_entry_on_the_other_side_and_puts_the_balance_back_once()
    {
        await using var bank = await Bank.Open();
        var deposit = bank.Account.Deposit(100m, November5);
        var withdrawal = bank.Account.Withdraw(30m, November5);
        bank.StandIn.BusinessDate = new DateOnly(2026, 12, 7);

        bank.Account.Undo(withdrawal);
        bank.Account.Undo(deposit);
        bank.Account.Undo(deposit);

        Assert.That(bank.Account.Transactions.Select(tx => (tx.Id, tx.Reversed)), Is.EqualTo(new[] { (1L, true), (2L, true) }));
        Assert.That(await bank.Call.Journal(bank.Account), Is.EqualTo(new[]
        {
            "1 S1 CREDIT 100.000000 [2026,11,5] [2026,12,6] deposit",
            "2 S2 DEBIT 30.000000 [2026,11,5] [2026,12,6] withdrawal",
            "3 S2 CREDIT 30.000000 [2026,11,5] [2026,12,7] withdrawal",
            "4 S1 DEBIT 100.000000 [2026,11,5] [2026,12,7] deposit",
        }));
        Assert.That(await bank.Call.Balance(bank.Account), Is.EqualTo("0.000000"));
    }

    [Test]
    public async Task The_business_date_comes_with_the_day_before_as_the_COB_date_and_with_none_set_the_list_is_empty()
    {
        await using var bank = await Bank.Open();
        bank.StandIn.BusinessDate = new DateOnly(2026, 12, 1);

        var dates = (await bank.Call.Get("/businessdate")).EnumerateArray().Select(entry => (entry.GetProperty("type").GetString(), entry.GetProperty("date").GetRawText())).ToList();
        bank.StandIn.BusinessDate = null;
        var none = await bank.Call.Get("/businessdate");

        Assert.That(dates, Is.EqualTo(new[] { ("BUSINESS_DATE", "[2026,12,1]"), ("COB_DATE", "[2026,11,30]") }));
        Assert.That(none.GetRawText(), Is.EqualTo("[]"));
    }

    [Test]
    public async Task A_journal_of_five_entries_is_cut_by_offset_and_limit_with_a_total_of_five()
    {
        await using var bank = await Bank.Open();
        for (var n = 1; n <= 5; n++)
        {
            bank.Account.Deposit(n);
        }

        for (var offset = 0; offset <= 6; offset++)
        {
            foreach (var limit in new[] { 1, 2, 200 })
            {
                var page = await bank.Call.Get(Caller.JournalPath(bank.Account.Id, 3, offset, limit));
                Assert.That(page.GetProperty("totalFilteredRecords").GetInt32(), Is.EqualTo(5), $"offset {offset} limit {limit}");
                Assert.That(
                    page.GetProperty("pageItems").EnumerateArray().Select(entry => entry.GetProperty("id").GetInt64()),
                    Is.EqualTo(Enumerable.Range(1, 5).Skip(offset).Take(limit).Select(id => (long)id)),
                    $"offset {offset} limit {limit}");
            }
        }
    }

    [Test]
    public async Task A_journal_holds_one_accounts_entries_on_its_control_account_with_details_only_when_asked()
    {
        await using var bank = await Bank.Open();
        var other = bank.StandIn.AddAccount("99-0001-0000010-000", bank.Product);
        bank.Account.Deposit(1m);
        other.Deposit(2m);

        var plain = await bank.Call.Get(Caller.JournalPath(bank.Account.Id, 3, 0, 200, details: false));
        var entry = plain.GetProperty("pageItems").EnumerateArray().Single();
        var otherGl = await bank.Call.Get(Caller.JournalPath(bank.Account.Id, 11, 0, 200));
        var noAccount = await bank.Call.Get(Caller.JournalPath(999, 3, 0, 200));

        Assert.That((entry.GetProperty("entityId").GetInt64(), entry.GetProperty("glAccountId").GetInt64()), Is.EqualTo((bank.Account.Id, 3L)));
        Assert.That(entry.TryGetProperty("transactionDetails", out _), Is.False);
        Assert.That(otherGl.GetRawText(), Is.EqualTo("{\"totalFilteredRecords\":0,\"pageItems\":[]}"));
        Assert.That(noAccount.GetRawText(), Is.EqualTo("{\"totalFilteredRecords\":0,\"pageItems\":[]}"));
        Assert.That(await bank.Call.Journal(other), Is.EqualTo(new[] { "2 S2 CREDIT 2.000000 [2026,12,6] [2026,12,6] deposit" }));
    }

    [Test]
    public async Task A_closed_account_is_still_found_with_its_history()
    {
        await using var bank = await Bank.Open();
        bank.Account.Deposit(1m);
        bank.Account.Withdraw(1m);
        bank.Account.Close();

        var account = await bank.Call.Account(Bank.Number);

        Assert.That(account.GetProperty("status").GetProperty("code").GetString(), Is.EqualTo("savingsAccountStatusType.closed"));
        Assert.That(await bank.Call.Journal(bank.Account), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Without_the_tenant_header_it_answers_400_and_with_another_password_401_in_the_frameworks_shape()
    {
        await using var bank = await Bank.Open();
        using var noTenant = new Caller(bank.StandIn, tenant: null);
        using var otherTenant = new Caller(bank.StandIn, tenant: "nosuch");
        using var otherPassword = new Caller(bank.StandIn, password: "not-the-password");

        var answers = new[] { await noTenant.Send("/businessdate"), await otherTenant.Send("/businessdate"), await otherPassword.Send("/businessdate") };

        Assert.That(answers.Select(answer => answer.Status), Is.EqualTo(new[] { 400, 400, 401 }));
        Assert.That(answers.Select(answer => answer.Body.GetProperty("error").GetString()), Is.EqualTo(new[] { "Bad Request", "Bad Request", "Unauthorized" }));
        Assert.That(answers.Select(answer => answer.Body.GetProperty("path").GetString()), Is.All.EqualTo("/fineract-provider/api/v1/businessdate"));
        Assert.That(answers.Select(answer => answer.Body.TryGetProperty("userMessageGlobalisationCode", out _)), Is.All.False);
    }

    [Test]
    public async Task Another_path_and_another_method_answer_404_in_the_frameworks_shape()
    {
        await using var bank = await Bank.Open();

        var write = await bank.Call.Send($"/savingsaccounts/external-id/{Bank.Number}/transactions?command=deposit", HttpMethod.Post);
        var method = await bank.Call.Send("/businessdate", HttpMethod.Post);
        var path = await bank.Call.Send("/clients");

        Assert.That(new[] { write.Status, method.Status, path.Status }, Is.All.EqualTo(404));
        Assert.That(new[] { write.Body, method.Body, path.Body }.Select(body => body.GetProperty("error").GetString()), Is.All.EqualTo("Not Found"));
        Assert.That(bank.Account.Transactions, Is.Empty);
    }

    [Test]
    public async Task Two_stand_ins_listen_at_two_ports_and_share_nothing()
    {
        await using var one = await Bank.Open();
        await using var two = await Bank.Open();

        one.Account.Deposit(1m);

        Assert.That(one.StandIn.BaseAddress.Port, Is.Not.EqualTo(two.StandIn.BaseAddress.Port));
        Assert.That(one.StandIn.BaseAddress.Host, Is.EqualTo("127.0.0.1"));
        Assert.That(await one.Call.Journal(one.Account), Has.Count.EqualTo(1));
        Assert.That(await two.Call.Journal(two.Account), Is.Empty);
    }
}
