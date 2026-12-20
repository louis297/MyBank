namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG6 R33 to R39 and R42: undo, postings made anew, what Fineract will not rewrite, and reverse.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class HistoryBehaviourChecks : BehaviourChecks
{
    private static readonly DateOnly November11 = new(2026, 11, 11);
    private static readonly DateOnly December1 = new(2026, 12, 1);
    private static readonly DateOnly December3 = new(2026, 12, 3);

    /// <summary>
    /// An account with 10,000.00 on 2026-11-01, 5,000.00 on 2026-11-11 and a withdrawal of 2,000.00 on 2026-11-21;
    /// <c>postInterest</c>; a deposit of 100.00 on 2026-12-03. Its interest is 38.00, its tax 6.65, its balance 13,131.35.
    /// </summary>
    private async Task<(CheckAccount Account, string Eleventh, long EleventhId, Tx Posting, Tx Tax)> PostedAndDepositedAfter()
    {
        var account = await OpenAccount();
        await Deposit(account, 10_000.00m, November1);
        var eleventh = NewTransactionId();
        var eleventhId = await Deposit(account, 5_000.00m, November11, eleventh);
        await Withdraw(account, 2_000.00m, new DateOnly(2026, 11, 21));
        await PostInterest(account);
        await Deposit(account, 100.00m, December3);

        var listed = await Listed(account);
        var posting = listed.Single(tx => tx.Kind == "interestPosting");
        var tax = listed.Single(tx => tx.Kind == "withholdTax");
        Assert.That((posting.Amount, tax.Amount), Is.EqualTo((38.00m, 6.65m)));
        Assert.That(await Balance(account), Is.EqualTo(13_131.35m));
        return (account, eleventh, eleventhId, posting, tax);
    }

    [Test]
    public async Task R33_R35_an_undo_marks_the_transaction_in_place_and_makes_the_interest_posting_before_it_anew()
    {
        var (account, eleventh, eleventhId, posting, tax) = await PostedAndDepositedAfter();
        var before = await Listed(account);

        var answer = Answered(await TransactionCommand(account, eleventh, "undo"), "undo");

        var after = await Listed(account);
        var undone = await TransactionById(account, eleventhId);
        Assert.That(Json.Long(answer, "resourceId"), Is.EqualTo(account.Id));
        Assert.That(
            (undone.Id, undone.Date, undone.Amount, undone.ExternalId, undone.Reversed, undone.IsReversal, undone.OriginalId, undone.RunningBalance),
            Is.EqualTo((eleventhId, November11, 5_000.00m, eleventh, true, false, 0L, 0m)));
        Assert.That(after.Where(tx => tx.Id == posting.Id || tx.Id == tax.Id).Select(tx => tx.Reversed), Is.EqualTo(new[] { true, true }));
        var added = after.Where(tx => before.All(old => old.Id != tx.Id)).ToList();
        Assert.That(
            added.Select(tx => (tx.Kind, tx.Amount, tx.Date, tx.SubmittedOn, tx.Reversed)).OrderBy(tx => tx.Kind),
            Is.EqualTo(new[] { ("interestPosting", 28.00m, December1, Today, false), ("withholdTax", 4.90m, December1, Today, false) }));
        Assert.That(added.Select(tx => tx.Id), Has.All.GreaterThan(Math.Max(posting.Id, tax.Id)));
        Assert.That(await Balance(account), Is.EqualTo(8_123.10m));

        Answered(await TransactionCommand(account, eleventh, "undo"), "a second undo");

        Assert.That(await Listed(account), Is.EqualTo(after));
        Assert.That(await Balance(account), Is.EqualTo(8_123.10m));
    }

    [Test]
    public async Task R34_an_undo_adds_two_journal_entries_with_the_sides_exchanged_and_marks_none_reversed()
    {
        var (account, eleventh, eleventhId, posting, tax) = await PostedAndDepositedAfter();

        Answered(await TransactionCommand(account, eleventh, "undo"), "undo");

        var cases = new (long Id, DateOnly Date, decimal Amount, string Debited, string Credited)[]
        {
            (eleventhId, November11, 5_000.00m, "1010-NZD", "2010-NZD"),
            (posting.Id, December1, 38.00m, "5010-NZD", "2010-NZD"),
            (tax.Id, December1, 6.65m, "2010-NZD", "2030-NZD"),
        };
        foreach (var (id, date, amount, debited, credited) in cases)
        {
            var entries = await JournalEntries(id);
            var described = string.Join("; ", entries);
            Assert.That(entries, Has.Count.EqualTo(4), described);
            Assert.That(
                entries.Select(entry => (entry.GlCode, entry.Debit, entry.Amount, entry.Date, entry.Reversed)),
                Is.EquivalentTo(new[]
                {
                    (debited, true, amount, date, false), (credited, false, amount, date, false),
                    (debited, false, amount, date, false), (credited, true, amount, date, false),
                }),
                described);
            var (first, added) = (entries.Take(2).ToList(), entries.Skip(2).ToList());
            Assert.That(first.Select(entry => (entry.GlCode, entry.Debit)), Is.EquivalentTo(new[] { (debited, true), (credited, false) }), described);
            Assert.That(added.Select(entry => entry.SubmittedOn), Is.All.EqualTo(Today), described);
            Assert.That(added.Select(entry => entry.TransactionId), Is.All.EqualTo($"S{id}"), described);
        }
    }

    [Test]
    public async Task R35_R42_a_back_dated_deposit_before_the_posting_makes_it_anew_one_after_changes_none_and_the_journal_explains_the_account()
    {
        var (account, eleventh, _, _, _) = await PostedAndDepositedAfter();
        Answered(await TransactionCommand(account, eleventh, "undo"), "undo");
        var made = (await Listed(account)).Where(tx => tx.Kind is "interestPosting" or "withholdTax" && !tx.Reversed).ToList();

        await Deposit(account, 3_000.00m, new DateOnly(2026, 11, 5));

        var listed = await Listed(account);
        Assert.That(listed.Where(tx => made.Any(old => old.Id == tx.Id)).Select(tx => tx.Reversed), Is.EqualTo(new[] { true, true }));
        var current = listed.Where(tx => tx.Kind is "interestPosting" or "withholdTax" && !tx.Reversed).ToList();
        Assert.That(current.Select(tx => (tx.Kind, tx.Amount, tx.Date)).OrderBy(tx => tx.Kind),
            Is.EqualTo(new[] { ("interestPosting", 35.80m, December1), ("withholdTax", 6.26m, December1) }));
        Assert.That(await Balance(account), Is.EqualTo(11_129.54m));

        await Deposit(account, 50.00m, new DateOnly(2026, 12, 2));

        var last = await Listed(account);
        Assert.That(last.Where(tx => tx.Kind is "interestPosting" or "withholdTax" && !tx.Reversed), Is.EqualTo(current));
        Assert.That(await Balance(account), Is.EqualTo(11_179.54m));

        var deposits = 0m;
        foreach (var tx in last)
        {
            foreach (var entry in (await JournalEntries(tx.Id)).Where(entry => entry.GlCode == "2010-NZD"))
            {
                deposits += entry.Debit ? -entry.Amount : entry.Amount;
            }
        }

        Assert.That(deposits, Is.EqualTo(11_179.54m));
    }

    [Test]
    public async Task R36_Fineract_refuses_an_undo_and_a_back_dated_withdrawal_that_a_later_balance_does_not_cover()
    {
        var account = await OpenAccount("CNZD");
        var deposit = NewTransactionId();
        await Deposit(account, 100.00m, November1, deposit);
        await Withdraw(account, 80.00m, new DateOnly(2026, 11, 2));

        var undo = await TransactionCommand(account, deposit, "undo");
        var withdrawal = await TryWithdraw(account, 50.00m, November1);

        AssertInvalid(undo, "validation.msg.savingsaccount.undotransaction.results.in.balance.going.negative");
        AssertLackOfMoney(withdrawal);
        Assert.That(await Balance(account), Is.EqualTo(20.00m));
    }

    [Test]
    public async Task R37_undoing_an_interest_posting_leaves_its_tax_and_the_next_postInterest_withholds_the_tax_a_second_time()
    {
        var account = await OpenAccount();
        await Deposit(account, 10_000.00m, November1);
        await PostInterest(account);
        var listed = await Listed(account);
        var posting = listed.Single(tx => tx.Kind == "interestPosting");
        var tax = listed.Single(tx => tx.Kind == "withholdTax");

        Answered(await TransactionCommand(account, posting.Id, "undo"), "undo of the interest posting");

        var undone = await Listed(account);
        var summary = Summary(await Get(account.Path));
        Assert.That((undone.Single(tx => tx.Id == posting.Id).Reversed, undone.Single(tx => tx.Id == tax.Id).Reversed), Is.EqualTo((true, false)));
        Assert.That(
            (Figure(summary, "totalInterestPosted"), Figure(summary, "totalWithholdTax"), Figure(summary, "accountBalance")),
            Is.EqualTo((0m, 5.25m, 9_994.75m)));

        await PostInterest(account);

        var again = await Listed(account);
        summary = Summary(await Get(account.Path));
        Assert.That(again.Where(tx => tx.Kind == "interestPosting" && !tx.Reversed).Select(tx => tx.Amount), Is.EqualTo(new[] { 30.00m }));
        Assert.That(again.Where(tx => tx.Kind == "withholdTax" && !tx.Reversed).Select(tx => tx.Amount), Is.EqualTo(new[] { 5.25m, 5.25m }));
        Assert.That((Figure(summary, "totalWithholdTax"), Figure(summary, "accountBalance")), Is.EqualTo((10.50m, 10_019.50m)));

        Answered(await TransactionCommand(account, tax.Id, "undo"), "undo of the first tax");

        Assert.That(await Balance(account), Is.EqualTo(10_024.75m));
    }

    [Test]
    public async Task R38_undoing_a_hold_marks_it_reversed_and_leaves_the_money_on_hold_until_it_is_released()
    {
        var account = await OpenAccount("CNZD");
        await Deposit(account, 100.00m, November1);
        var hold = NewTransactionId();
        Answered(await TryHold(account, 5.00m, Today, hold), "hold");

        Answered(await TransactionCommand(account, hold, "undo"), "undo of the hold");

        var held = await Get(account.Path);
        Assert.That((await Listed(account)).Single(tx => tx.ExternalId == hold).Reversed, Is.True);
        Assert.That((Figure(held, "savingsAmountOnHold"), Figure(Summary(held), "availableBalance")), Is.EqualTo((5.00m, 95.00m)));

        var release = NewTransactionId();
        Answered(await TryRelease(account, hold, release), "release");

        Assert.That(Figure(Summary(await Get(account.Path)), "availableBalance"), Is.EqualTo(100.00m));
        Assert.That((await Listed(account)).Single(tx => tx.Kind == "release").Reversed, Is.True);
    }

    /// <summary>
    /// An account with 10,000.00 on 2026-11-01 and 5,000.00 on 2026-11-11; <c>postInterest</c>, which posts 40.00 and
    /// withholds 7.00; a deposit of 700.00 on 2026-12-03.
    /// </summary>
    private async Task<(CheckAccount Account, string Eleventh, string Third, long ThirdId)> ToReverse()
    {
        var account = await OpenAccount();
        await Deposit(account, 10_000.00m, November1);
        var eleventh = NewTransactionId();
        await Deposit(account, 5_000.00m, November11, eleventh);
        await PostInterest(account);
        var listed = await Listed(account);
        Assert.That(
            listed.Where(tx => tx.Kind != "deposit").Select(tx => (tx.Kind, tx.Amount)).OrderBy(tx => tx.Kind),
            Is.EqualTo(new[] { ("interestPosting", 40.00m), ("withholdTax", 7.00m) }));
        var third = NewTransactionId();
        var thirdId = await Deposit(account, 700.00m, December3, third);
        return (account, eleventh, third, thirdId);
    }

    [Test]
    public async Task R39_reverse_of_a_transaction_with_an_interest_posting_after_it_is_a_failure_500_and_changes_nothing()
    {
        var (account, eleventh, _, _) = await ToReverse();
        var before = await ReadAccount(account);

        var failure = await Assert.ThrowsAsync<FineractFailure>(() => TransactionCommand(account, eleventh, "reverse"));

        var after = await ReadAccount(account);
        Assert.That((failure!.Kind, failure.Status), Is.EqualTo((FailureKind.Unexpected, (int?)500)));
        Assert.That(
            after.GetProperty("transactions").EnumerateArray().Select(Tx.Read),
            Is.EqualTo(before.GetProperty("transactions").EnumerateArray().Select(Tx.Read)));
        Assert.That(Summary(after).GetRawText(), Is.EqualTo(Summary(before).GetRawText()));
    }

    [Test]
    public async Task R39_reverse_with_no_interest_posting_after_marks_the_transaction_and_adds_one_the_search_does_not_list_and_the_journal_does_not_hold()
    {
        var (account, _, third, thirdId) = await ToReverse();

        var answer = Answered(await TransactionCommand(account, third, "reverse"), "reverse");

        var addedId = Json.Long(answer, "resourceId")!.Value;
        var added = await TransactionById(account, addedId);
        Assert.That(addedId, Is.Not.EqualTo(thirdId));
        Assert.That((await TransactionById(account, thirdId)).Reversed, Is.True);
        Assert.That(
            (added.Kind, added.Amount, added.Date, added.IsReversal, added.OriginalId, added.ExternalId, added.Reversed),
            Is.EqualTo(("deposit", 700.00m, December3, true, thirdId, (string?)null, false)));
        Assert.That((await Listed(account)).Select(tx => tx.Id), Has.Member(addedId));
        Assert.That((await Searched(account)).Select(tx => tx.Id), Has.No.Member(addedId));
        Assert.That(await JournalEntries(thirdId), Has.Count.EqualTo(4));
        Assert.That(await JournalEntries(addedId), Is.Empty);
        Assert.That(await Balance(account), Is.EqualTo(15_033.00m));
    }
}
