using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG6 R40 to R45: holds, the GL, what Fineract refuses of a customer and an account, and transfers.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class HoldsGlTransfersBehaviourChecks : BehaviourChecks
{
    private static readonly DateOnly December1 = new(2026, 12, 1);

    // ---- R40 ----

    [Test]
    public async Task R40_a_hold_changes_the_running_balance_and_not_the_balance_and_a_release_puts_it_back()
    {
        var account = await OpenAccount("CNZD");
        await Deposit(account, 21.00m, November1);
        var hold = NewTransactionId();

        Answered(await TryHold(account, 5.00m, Today, hold), "hold");

        var read = await Get(account.Path);
        var held = (await Listed(account)).Single(tx => tx.ExternalId == hold);
        Assert.That((held.Kind, held.Side, held.RunningBalance), Is.EqualTo(("onHold", "DEBIT", 16.00m)));
        Assert.That(
            (Figure(Summary(read), "accountBalance"), Figure(Summary(read), "availableBalance"), Figure(read, "savingsAmountOnHold")),
            Is.EqualTo((21.00m, 16.00m, 5.00m)));
        Assert.That(await JournalEntries(held.Id), Is.Empty);

        var deposit = await Deposit(account, 10.00m, Today);

        Assert.That((await TransactionById(account, deposit)).RunningBalance, Is.EqualTo(26.00m));
        Assert.That(await Balance(account), Is.EqualTo(31.00m));
        AssertLackOfMoney(await TryWithdraw(account, 30.00m, Today));
        AssertInvalid(
            await TryHold(account, 1.00m, new DateOnly(2026, 12, 2), NewTransactionId()),
            "validation.msg.savingsaccount.date.validation.msg.date.can.not.be.before.last.transaction.date");

        Answered(await TryRelease(account, hold, NewTransactionId()), "release");

        var listed = await Listed(account);
        var release = listed.Single(tx => tx.Kind == "release");
        Assert.That((release.Side, release.RunningBalance), Is.EqualTo(("CREDIT", 31.00m)));
        Assert.That(listed.Single(tx => tx.ExternalId == hold).ReleaseId, Is.EqualTo(release.Id));
        Assert.That(Figure(Summary(await Get(account.Path)), "availableBalance"), Is.EqualTo(31.00m));
        Assert.That(await JournalEntries(release.Id), Is.Empty);
        AssertInvalid(
            await TryRelease(account, hold, NewTransactionId()),
            "validation.msg.savingsaccount.amount.validation.msg.amount.is.not.on.hold");
    }

    // ---- R41 to R43 ----

    [Test]
    public async Task R41_each_transaction_books_two_journal_entries_on_the_GL_accounts_of_cash_accounting()
    {
        var account = await OpenAccount();
        await Deposit(account, 10_000.00m, November1);
        await PostInterest(account);
        var withdrawal = await Withdraw(account, 300.00m, Today);

        var listed = await Listed(account);
        var cases = listed.Select(tx => tx.Kind switch
        {
            "deposit" => (tx, "1010-NZD", "2010-NZD"),
            "interestPosting" => (tx, "5010-NZD", "2010-NZD"),
            "withholdTax" => (tx, "2010-NZD", "2030-NZD"),
            _ => (tx, "2010-NZD", "1010-NZD"),
        }).ToList();

        Assert.That(listed.Select(tx => tx.Id), Has.Member(withdrawal));
        Assert.That(cases.Select(item => item.tx.Kind), Is.EquivalentTo(new[] { "deposit", "interestPosting", "withholdTax", "withdrawal" }));
        foreach (var (tx, debited, credited) in cases)
        {
            var entries = await JournalEntries(tx.Id);
            Assert.That(
                entries.Select(entry => (entry.GlCode, entry.Debit, entry.Amount, entry.Date, entry.Currency, entry.TransactionId)),
                Is.EquivalentTo(new[]
                {
                    (debited, true, tx.Amount, tx.Date, "NZD", $"S{tx.Id}"),
                    (credited, false, tx.Amount, tx.Date, "NZD", $"S{tx.Id}"),
                }),
                tx.Kind);
        }
    }

    [Test]
    public async Task R43_after_a_back_dated_transaction_the_entry_with_the_highest_id_does_not_carry_the_last_balance_and_the_latest_by_date_does()
    {
        var account = await OpenAccount("CNZD");
        await Deposit(account, 10.00m, Today);
        var backDated = await Deposit(account, 20.00m, new DateOnly(2026, 11, 5));
        Assert.That((await JournalEntries(backDated)).Select(entry => entry.Computed), Is.EqualTo(new[] { false, false }));

        var job = await RunJob(Job.Used);

        var deposits = (await GlAccountIds())["2010-NZD"];
        var figure = await TrialBalanceCredit("2010-NZD");
        var highest = Entry.Read((await Get(
            $"/journalentries?glAccountId={deposits}&orderBy=id&sortOrder=DESC&limit=1&runningBalance=true")).GetProperty("pageItems")[0]);
        var latest = Entry.Read((await Get(
            $"/journalentries?glAccountId={deposits}&fromDate={Text(Today)}&toDate={Text(Today)}&dateFormat={DateFormat}&locale=en&orderBy=id&sortOrder=DESC&limit=1&runningBalance=true")).GetProperty("pageItems")[0]);
        Assert.That(job.Status, Is.EqualTo(Job.Success));
        Assert.That((highest.TransactionId, highest.Date, highest.Computed), Is.EqualTo(($"S{backDated}", new DateOnly(2026, 11, 5), true)));
        Assert.That(highest.RunningBalance, Is.Not.EqualTo(figure));
        Assert.That((latest.Date, latest.Computed, latest.RunningBalance), Is.EqualTo((Today, true, figure)));
    }

    /// <summary>The credit figure of a GL account in Fineract's report <c>Trial Balance Table</c> up to the business date (LG5).</summary>
    private async Task<decimal> TrialBalanceCredit(string code)
    {
        var rows = await Get($"/runreports/Trial%20Balance%20Table?R_officeId=1&R_startDate=2009-01-01&R_endDate={Text(Today)}&genericResultSet=false");
        var row = rows.EnumerateArray().Single(row => row.GetProperty("glcode").GetString() == code);
        return Json.Decimal(row, "credit") ?? -(Json.Decimal(row, "debit") ?? 0m);
    }

    // ---- R44 and R45 ----

    [Test]
    public async Task R44_Fineract_refuses_a_second_customer_or_account_with_an_external_id_in_use_a_second_approval_and_a_deposit_without_a_payment_type()
    {
        var account = await OpenAccount();

        var customer = await Client.Send(HttpMethod.Post, "/clients", CustomerBody(account.CustomerExternalId, November1));
        var second = await Client.Send(HttpMethod.Post, "/savingsaccounts", AccountBody(account.ClientId, "SNZD", account.ExternalId, November1));
        var approve = await Client.Send(HttpMethod.Post, $"{account.Path}?command=approve", new JsonObject
        {
            ["approvedOnDate"] = Text(November1),
            ["dateFormat"] = DateFormat,
            ["locale"] = "en",
        });
        var body = MoneyBody(November1, 10.00m, NewTransactionId());
        body.Remove("paymentTypeId");
        var deposit = await Client.Send(HttpMethod.Post, $"{account.Path}/transactions?command=deposit", body);

        AssertRefused(customer, 403, "error.msg.client.duplicate.externalId");
        AssertRefused(second, 403, "error.msg.savingsaccount.unknown.data.integrity.issue");
        AssertInvalid(approve, "validation.msg.savingsaccount.approval.not.in.submittedandpendingapproval.state");
        AssertInvalid(deposit, "validation.msg.savingsaccount.transaction.paymentTypeId.cannot.be.blank");
        Assert.That(await Listed(account), Is.Empty);
    }

    [Test]
    public async Task R45_a_transfer_between_two_accounts_is_refused_404_for_no_GL_account_is_named_for_transfers()
    {
        var mappings = await Get("/financialactivityaccounts");
        if (mappings.ValueKind != JsonValueKind.Array || mappings.GetArrayLength() != 0)
        {
            Assert.Fail($"The legacy bank has a financial activity mapping that LG2 does not load: {mappings.GetRawText()}");
        }

        var from = await OpenAccount("CNZD");
        var to = await OpenAccount("CNZD");
        await Deposit(from, 1_000.00m, November1);

        var transfer = await Client.Send(HttpMethod.Post, "/accounttransfers", new JsonObject
        {
            ["fromOfficeId"] = ReferenceData.OfficeId,
            ["fromClientId"] = from.ClientId,
            ["fromAccountType"] = 2,
            ["fromAccountId"] = from.Id,
            ["toOfficeId"] = ReferenceData.OfficeId,
            ["toClientId"] = to.ClientId,
            ["toAccountType"] = 2,
            ["toAccountId"] = to.Id,
            ["transferDate"] = Text(Today),
            ["transferAmount"] = 100,
            ["transferDescription"] = "check",
            ["dateFormat"] = DateFormat,
            ["locale"] = "en",
        });

        AssertRefused(transfer, 404, "error.msg.resource.not.found", "error.msg.financialActivityAccount.not.found");
        Assert.That((await Listed(from)).Count, Is.EqualTo(1));
        Assert.That(await Listed(to), Is.Empty);
    }
}
