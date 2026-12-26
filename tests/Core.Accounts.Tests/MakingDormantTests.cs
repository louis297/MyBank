using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE5 R9, R10, R12, R15 and R16: EOD makes dormant the accounts that no customer has used for the dormancy period of their product.</summary>
public sealed class MakingDormantTests : DormancyFixture
{
    [Test]
    public async Task An_account_that_was_not_used_for_its_period_is_made_dormant_in_the_close_of_its_dormancy_date()
    {
        await InNovember();
        var account = await Used();
        await CloseUpTo(November(3));
        Assert.That(await StateOf(account), Is.EqualTo(AccountState.Open));
        var (before, postings) = ((await BalanceRow(account))!, await CountOfPostings());

        await CloseUpTo(November(4));

        Assert.That(await BalanceRow(account), Is.EqualTo(before.InState(AccountState.Dormant, November(4))), "nothing but the state has changed");
        Assert.That(await CountOfPostings(), Is.EqualTo(postings));
        var change = (await Changes(account)).Single();
        Assert.That((change.FromState, change.ToState, change.ChangedOn, change.ChangedBy, change.ChangedAt), Is.EqualTo((AccountState.Open, AccountState.Dormant, November(4), "eod", Afternoon)));
        Assert.That((change.RequestId, change.Reason), Is.EqualTo(($"EOD-DOR-2026-11-04-{await Key(account)}", "Unused since 2026-11-01, for 3 business dates.")));
    }

    [Test]
    public async Task A_use_on_the_dormancy_date_keeps_the_account_open_for_another_period()
    {
        await InNovember();
        var account = await Used();
        await CloseUpTo(November(3));
        await Posted(Debit(account, NzdOf(10m), await Cash()));

        await CloseUpTo(November(6));
        Assert.That(await StateOf(account), Is.EqualTo(AccountState.Open));
        await CloseUpTo(November(7));

        Assert.That(await ChangesOf(account), Is.EqualTo(new[] { "2026-11-07 Open Dormant eod" }));
    }

    [Test]
    public async Task An_account_that_was_never_used_is_made_dormant_by_its_opening_date()
    {
        await InNovember();
        await CloseUpTo(November(1));
        var account = await UnderAPeriodOf(3);

        await CloseUpTo(November(4));
        Assert.That(await StateOf(account), Is.EqualTo(AccountState.Open));
        await CloseUpTo(November(5));

        Assert.That(await StateOf(account), Is.EqualTo(AccountState.Dormant));
    }

    [Test]
    public async Task An_account_with_no_period_one_that_is_dormant_and_one_that_is_closed_are_passed_over()
    {
        await InNovember();
        var (without, dormant, closed) = (await NewAccount(), await UnderAPeriodOf(3), await UnderAPeriodOf(3));
        await CloseUpTo(November(1));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(dormant, AccountState.Dormant));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(closed, AccountState.Closed));

        await CloseUpTo(November(4));

        Assert.That(await StateOf(without), Is.EqualTo(AccountState.Open));
        Assert.That(await ChangesOf(dormant), Is.EqualTo(new[] { "2026-11-02 Open Dormant local" }));
        Assert.That(await ChangesOf(closed), Is.EqualTo(new[] { "2026-11-02 Open Closed local" }));
    }

    [Test]
    public async Task Neither_a_hold_nor_an_account_freeze_nor_the_balance_stands_in_the_way()
    {
        await InNovember();
        var (cash, held, frozen, empty, below) = (await Cash(), await Used(), await Used(), await UnderAPeriodOf(3), await Used());
        var hold = await Placed(PlaceHold(held, NzdOf(60m)));
        var freeze = await Placed(PlaceFreeze(frozen, FreezeBlocks.AllActivity));
        var credit = await Posted(Credit(below, NzdOf(50m), cash));
        await Posted(Debit(below, NzdOf(150m), cash));
        await Posted(Reverse(credit.Id));

        await CloseUpTo(November(4));

        Assert.That(await StatesOf([held, frozen, empty, below]), Is.All.EqualTo(AccountState.Dormant));
        Assert.That((await MoneyOf(held), await MoneyOf(empty), await MoneyOf(below)), Is.EqualTo(((100m, 60m, 40m), (0m, 0m, 0m), (-50m, 0m, -50m))));
        Assert.That((await ReleaseOf(hold), (await ReadAccount(frozen))?.Freeze?.Id), Is.EqualTo(((Store.HoldReleaseRecord?)null, freeze)));
    }

    [Test]
    public async Task An_account_that_EOD_made_dormant_takes_and_refuses_what_a_dormant_account_does()
    {
        await InNovember();
        var (cash, account) = (await Cash(), await Used());
        var credit = await Posted(Credit(account, NzdOf(50m), cash));
        await CloseUpTo(November(4));

        Assert.That(await Debit(account, NzdOf(10m), cash), Is.EqualTo(Refused(new AccountPostingRefusal.AccountDormant(account))));
        Assert.That(await PlaceHold(account, NzdOf(10m)), Is.EqualTo(NoHold(new RestraintRefusal.AccountDormant(account))));
        await Posted(Reverse(credit.Id));
        await Posted(Credit(account, NzdOf(5m), cash));

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(105m), 4).InState(AccountState.Dormant, November(5))), "the credit is a use, and opens nothing");
        await CloseUpTo(November(5));
        Assert.That(await ChangesOf(account), Has.Count.EqualTo(1));
    }

    /// <summary>With the steps of the hosts: a dormant account earns, is paid and is taxed as an open one is.</summary>
    [Test]
    public async Task An_account_that_EOD_made_dormant_goes_on_earning_interest()
    {
        await InNovember();
        var savings = await Savings(dormancyPeriod: 3);
        var account = await Account(new AccountContent(await Customer(), savings));
        await Posted(Credit(account, NzdOf(1000m), await Cash()));

        await OnDate(BusinessDate.Of(2026, 12, 2));

        Assert.That(await ChangesOf(account), Is.EqualTo(new[] { "2026-11-04 Open Dormant eod" }));
        Assert.That(await Scalar(Database.Core, "SELECT CONCAT(COUNT(*), ' ', SUM(Amount)) FROM core.Accrual WHERE BusinessDate <= '2026-11-30'"), Is.EqualTo("30 3.00000000"));
        Assert.That(
            (await Scalar(Database.Core, "SELECT COUNT(*) FROM core.InterestPayment"), await Scalar(Database.Core, "SELECT COUNT(*) FROM core.Withholding")), Is.EqualTo((1, 1)));
        Assert.That((await BalanceRow(account))?.State, Is.EqualTo(AccountState.Dormant));
    }

    [Test]
    public async Task It_answers_how_many_were_made_dormant_for_the_date_also_when_it_is_run_again()
    {
        await InNovember();
        var due = new[] { await Used(), await UnderAPeriodOf(3), await UnderAPeriodOf(2) };
        await NewAccount();
        await UnderAPeriodOf(4);
        await RunUpTo(November(3));
        await StartTheClose(November(4));

        Assert.That(await MakeDormant(November(4)), Is.EqualTo(new MakeDormantOutcome.MadeDormant(3)));
        Assert.That(await MakeDormant(November(4)), Is.EqualTo(new MakeDormantOutcome.MadeDormant(3)));

        foreach (var account in due)
        {
            Assert.That(await ChangesOf(account), Is.EqualTo(new[] { "2026-11-04 Open Dormant eod" }));
        }
    }

    /// <summary>Where the work is cut off: before a page, or inside it, and there after its changes of state or after its first balance row.</summary>
    public enum Place
    {
        Before,
        AfterTheChangesOfState,
        AfterABalanceRow,
    }

    [Test]
    public async Task Cut_off_at_any_place_it_is_done_by_the_next_run([Values(1, 2, 3)] int page, [Values] Place place)
    {
        await InNovember();
        var accounts = await FiveAccountsThatAreDue();
        var done = (page - 1) * 2;

        if (place == Place.Before)
        {
            Assert.That(await StoppedBefore(page), Is.EqualTo(new MakeDormantOutcome.Stopped()));
        }
        else
        {
            var refused = await Key(accounts[Math.Min(place == Place.AfterABalanceRow ? done + 1 : done, 4)]);
            await AsTheOwner($"ALTER TABLE core.AccountBalance WITH NOCHECK ADD CONSTRAINT CK_AccountBalance_OfTheTest CHECK (AccountId <> {refused} OR AccountState <> N'dormant')");
            Assert.That(() => MakeDormant(November(4), page: 2), Throws.Exception);
            await AsTheOwner("ALTER TABLE core.AccountBalance DROP CONSTRAINT CK_AccountBalance_OfTheTest");
        }

        for (var at = 0; at < accounts.Count; at++)
        {
            Assert.That(await ChangesOf(accounts[at]), Has.Count.EqualTo(at < done ? 1 : 0), "the pages that committed, and no other");
            Assert.That(await StateOf(accounts[at]), Is.EqualTo(at < done ? AccountState.Dormant : AccountState.Open));
        }

        Assert.That(await MakeDormant(November(4), page: 2), Is.EqualTo(new MakeDormantOutcome.MadeDormant(5)));

        await EachIsDormantByOneChange(accounts);
    }

    [Test]
    public async Task Two_at_once_make_each_account_dormant_once()
    {
        await InNovember();
        var accounts = await FiveAccountsThatAreDue();

        var both = await Task.WhenAll(Task.Run(() => MakeDormant(November(4), page: 2)), Task.Run(() => MakeDormant(November(4), page: 2)));

        Assert.That(both, Is.All.EqualTo(new MakeDormantOutcome.MadeDormant(5)));
        await EachIsDormantByOneChange(accounts);
        Assert.That(Meter.Counted, Is.EqualTo(5));
    }

    /// <summary>Both have read the account as open when each asks for the lock on it.</summary>
    [Test]
    public async Task Of_two_that_found_an_account_due_the_second_finds_it_dormant_under_its_lock()
    {
        await InNovember();
        var account = await Used();
        await RunUpTo(November(3));
        await StartTheClose(November(4));

        var both = await BothAtOnce(account, () => MakeDormantPatiently(), () => MakeDormantPatiently());

        Assert.That(both, Is.EqualTo((new MakeDormantOutcome.MadeDormant(1), new MakeDormantOutcome.MadeDormant(1))));
        await EachIsDormantByOneChange([account]);
    }

    [Test]
    public async Task With_a_bank_posting_to_the_account_at_the_same_moment_neither_loses_what_the_other_wrote()
    {
        await InNovember();
        var account = await Used();
        var payable = await Database.OpenGlAccount(GlAccountType.Liability, Nzd, clock: Clock);
        await RunUpTo(November(3));
        await StartTheClose(November(4));

        var (dormant, posted) = await BothAtOnce(account, () => MakeDormantPatiently(), async () => await PaidIn(account, payable, Patient));

        Assert.That((dormant, posted), Is.EqualTo((new MakeDormantOutcome.MadeDormant(1), true)));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(101m), 2, November(1)).InState(AccountState.Dormant, November(4))));
    }

    [Test]
    public async Task For_a_date_that_is_not_closing_it_writes_nothing()
    {
        await InNovember();
        var account = await Used();
        await RunUpTo(November(4));

        Assert.That(await MakeDormant(November(5)), Is.EqualTo(new MakeDormantOutcome.NotClosing(NotClosingReason.Open)));
        Assert.That(await MakeDormant(November(4)), Is.EqualTo(new MakeDormantOutcome.NotClosing(NotClosingReason.Closed)));
        Assert.That(await MakeDormant(November(6)), Is.EqualTo(new MakeDormantOutcome.NotClosing(NotClosingReason.NotReached)));

        Assert.That(await ChangesOf(account), Is.Empty);
        Assert.That(DormancyLog.Entries, Is.Empty);
    }

    [Test]
    public async Task When_the_store_does_not_grant_its_locks_it_is_to_be_asked_again()
    {
        await InNovember();
        var account = await Used();
        await RunUpTo(November(3));
        await StartTheClose(November(4));

        await using (await HeldBalance.AsAPosting(Database, account))
        {
            Assert.That(await Making(lockTimeout: Brief).MakeDormant(November(4), CancellationToken.None, CancellationToken.None), Is.EqualTo(new MakeDormantOutcome.TryAgainLater()));
        }

        Assert.That(await ChangesOf(account), Is.Empty);
        Assert.That(await MakeDormant(November(4)), Is.EqualTo(new MakeDormantOutcome.MadeDormant(1)));
    }

    [Test]
    public async Task An_account_that_was_due_on_a_date_that_closed_without_it_is_made_dormant_in_the_next_close_that_has_it()
    {
        await InNovember();
        var account = await Used();
        await RunUpTo(November(4));
        Assert.That(await StateOf(account), Is.EqualTo(AccountState.Open));

        await CloseUpTo(November(5));

        Assert.That(await ChangesOf(account), Is.EqualTo(new[] { "2026-11-05 Open Dormant eod" }));
        Assert.That((await Changes(account)).Single().Reason, Is.EqualTo("Unused since 2026-11-01, for 3 business dates."));
    }

    [Test]
    public async Task When_no_product_sets_a_period_none_is_made_dormant()
    {
        await InNovember();
        await NewAccount();
        await RunUpTo(November(3));
        await StartTheClose(November(4));

        Assert.That(await MakeDormant(November(4)), Is.EqualTo(new MakeDormantOutcome.MadeDormant(0)));
    }

    [Test]
    public async Task An_account_that_an_operator_makes_open_again_has_a_whole_period_more()
    {
        await InNovember();
        var account = await Used();
        await CloseUpTo(November(5));
        await Changed(AccountState.Dormant, AccountState.Open, ChangeState(account, AccountState.Open));

        await CloseUpTo(November(8));
        Assert.That(await StateOf(account), Is.EqualTo(AccountState.Open));
        await CloseUpTo(November(9));

        Assert.That(await ChangesOf(account), Is.EqualTo(new[] { "2026-11-04 Open Dormant eod", "2026-11-06 Dormant Open local", "2026-11-09 Open Dormant eod" }));
        Assert.That((await Changes(account))[2].Reason, Is.EqualTo("Unused since 2026-11-06, for 3 business dates."));
    }

    [Test]
    public async Task An_operator_makes_an_account_dormant_that_is_not_due_and_opens_it_again()
    {
        await InNovember();
        var (without, notDue) = (await NewAccount(), await UnderAPeriodOf(3));

        foreach (var account in new[] { without, notDue })
        {
            await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));
            await Changed(AccountState.Dormant, AccountState.Open, ChangeState(account, AccountState.Open));
        }
    }

    [Test]
    public async Task An_account_that_EOD_made_dormant_and_that_holds_nothing_is_closed_by_an_operator()
    {
        await InNovember();
        var account = await UnderAPeriodOf(3);
        await CloseUpTo(November(4));

        await Changed(AccountState.Dormant, AccountState.Closed, ChangeState(account, AccountState.Closed));

        Assert.That(await ChangesOf(account), Is.EqualTo(new[] { "2026-11-04 Open Dormant eod", "2026-11-05 Dormant Closed local" }));
    }

    /// <summary>R15: a page that is held open once it has the locks on its accounts.</summary>
    [Test]
    public async Task A_page_holds_the_accounts_that_it_makes_dormant_and_no_other_and_the_close_does_not_finish_meanwhile()
    {
        await InNovember();
        var (due, passedOver) = (await Used(), await NewAccount());
        var payable = await Database.OpenGlAccount(GlAccountType.Liability, Nzd, clock: Clock);
        await RunUpTo(November(3));
        await StartTheClose(November(4));
        using var clock = new HeldClock(Clock);
        var page = Task.Run(() => Making(time: clock).MakeDormant(November(4), CancellationToken.None, CancellationToken.None));
        Assert.That(await Task.WhenAny(clock.Came, page), Is.Not.SameAs(page), "the page asks for the time once it has its locks");

        Assert.That((await HeldBalance.IsHeld(Database, due), await HeldBalance.IsHeld(Database, passedOver)), Is.EqualTo((true, false)));
        Assert.That(await PaidIn(due, payable, Brief), Is.False);
        Assert.That(await PaidIn(passedOver, payable, Brief), Is.True);
        Assert.That(await Closing(Brief).Finish(November(4), CancellationToken.None), Is.InstanceOf<FinishCloseOutcome.TryAgainLater>());

        clock.GoOn();
        Assert.That(await page, Is.EqualTo(new MakeDormantOutcome.MadeDormant(1)));
        await EndTheClose(November(4));
    }

    [Test]
    public async Task It_logs_the_date_and_the_number_once_and_counts_each_account_once_and_names_none()
    {
        await InNovember();
        var accounts = await FiveAccountsThatAreDue();

        Assert.That(await Making(2).MakeDormant(November(4), new CancellationToken(canceled: true), CancellationToken.None), Is.EqualTo(new MakeDormantOutcome.Stopped()));
        Assert.That((DormancyLog.Entries.Count, Meter.Counted), Is.EqualTo((0, 0L)));
        Assert.That(await StoppedBefore(2), Is.EqualTo(new MakeDormantOutcome.Stopped()));
        Assert.That(Meter.Counted, Is.EqualTo(2));
        await MakeDormant(November(4), page: 2);

        Assert.That(DormancyLog.At(LogLevel.Information).Select(entry => entry.Message), Is.EqualTo(new[] { "The unused accounts of the business date 2026-11-04 are dormant: EOD made 5 so for it." }));
        Assert.That(DormancyLog.Entries.Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Debug, LogLevel.Debug, LogLevel.Debug, LogLevel.Information }));
        Assert.That(Meter.Counted, Is.EqualTo(5));
        foreach (var account in accounts)
        {
            Assert.That(DormancyLog.Entries.Select(entry => entry.Message), Has.None.Contains(account.Value));
        }
    }

    /// <summary>An account under a product with a period of 3, credited with 100.00 on the business date.</summary>
    private async Task<AccountNumber> Used()
    {
        var account = await UnderAPeriodOf(3);
        await Posted(Credit(account, NzdOf(100m), await Cash()));
        return account;
    }

    /// <summary>Five accounts that were never used, all due on 2026-11-04, which is closing.</summary>
    private async Task<IReadOnlyList<AccountNumber>> FiveAccountsThatAreDue()
    {
        var accounts = new List<AccountNumber>();
        for (var account = 0; account < 5; account++)
        {
            accounts.Add(await UnderAPeriodOf(3));
        }

        await RunUpTo(November(3));
        await StartTheClose(November(4));
        return accounts;
    }

    /// <summary>Asks for a stop once the pages before this one, of two accounts each, have committed.</summary>
    private async Task<MakeDormantOutcome> StoppedBefore(int page)
    {
        using var stop = new CancellationTokenSource();
        if (page == 1)
        {
            await stop.CancelAsync();
        }

        return await Making(2, log: new AfterPages<MakingDormant>(page - 1, () => stop.CancelAsync())).MakeDormant(November(4), stop.Token, CancellationToken.None);
    }

    private Task<MakeDormantOutcome> MakeDormantPatiently() => Making(lockTimeout: Patient).MakeDormant(November(4), CancellationToken.None, CancellationToken.None);

    private async Task EachIsDormantByOneChange(IReadOnlyList<AccountNumber> accounts)
    {
        foreach (var account in accounts)
        {
            Assert.That(await ChangesOf(account), Is.EqualTo(new[] { "2026-11-04 Open Dormant eod" }));
        }

        Assert.That(await StatesOf(accounts), Is.All.EqualTo(AccountState.Dormant));
    }

    /// <summary>Pays 1.00 of interest into an account for the close of 2026-11-04, and says whether the store granted the locks.</summary>
    private async Task<bool> PaidIn(AccountNumber account, GlAccountNumber payable, TimeSpan lockTimeout)
    {
        PostsInterestAlone = true;
        var asked = BankPosting.Of(NewReference(), PostingKind.Interest, await IdOf(account), Side.Credit, NzdOf(1m), payable);
        var postings = new BankPostings(Taking, new PostingEngine(Taking, Clock), Postings);
        return await Transactions(lockTimeout).RecordOnce((transaction, token) => postings.Post(transaction, [asked], November(4), AskedBy.Of("eod"), token), CancellationToken.None)
            is UseCaseOutcome<BankPostingsOutcome>.Done { Value: BankPostingsOutcome.Answered { Answers: [BankPostingAnswer.Posted] } };
    }

    private async Task AsTheOwner(string statement) => Assert.That(await ErrorOf(Database.Owner, statement), Is.Null);
}
