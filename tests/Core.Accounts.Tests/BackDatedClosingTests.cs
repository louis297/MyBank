using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE6 R8: no account is closed on a business date on which a back-dated posting was booked to it.</summary>
public sealed class BackDatedClosingTests : RestraintFixture
{
    [Test]
    public async Task On_the_day_of_a_back_dated_posting_an_account_is_not_closed_and_on_the_next_it_is()
    {
        await InFastForward();
        var (cash, account, request) = (await Cash(), await Account(new AccountContent(await Customer(), await Savings())), NewRequest());
        await OnDay(5);
        await Posted(Credit(account, NzdOf(100m), cash, valueDate: Day(3)));
        await Posted(Debit(account, NzdOf(100m), cash));

        Assert.That(await ChangeState(account, AccountState.Closed, request), Is.EqualTo(BackDatedOn(5)));

        Assert.That((await StateOf(account), (await Changes(account)).Count), Is.EqualTo(((AccountState?)AccountState.Open, 0)));
        Assert.That(ChangingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Refused to change the state of an account for the request {request}: backDatedToday."),
        }));
        await OnDay(6);
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(account, AccountState.Closed, request));
    }

    [Test]
    public async Task The_reversal_of_a_posting_of_an_earlier_date_is_a_back_dated_posting_too()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        await OnDay(2);
        var credit = await Posted(Credit(account, NzdOf(100m), cash));
        await OnDay(5);
        await Posted(Reverse(credit.Id));

        Assert.That(await ChangeState(account, AccountState.Closed), Is.EqualTo(BackDatedOn(5)));
    }

    [Test]
    public async Task What_was_booked_the_date_before_and_what_has_the_date_as_its_value_date_stand_in_no_way()
    {
        await InFastForward();
        var (cash, before, today) = (await Cash(), await NewAccount(), await NewAccount());
        await OnDay(4);
        await Posted(Credit(before, NzdOf(100m), cash, valueDate: Day(2)));
        await OnDay(5);
        await Posted(Debit(before, NzdOf(100m), cash));
        var credit = await Posted(Credit(today, NzdOf(100m), cash, valueDate: Day(5)));
        await Posted(Reverse(credit.Id));

        await Changed(AccountState.Open, AccountState.Closed, ChangeState(before, AccountState.Closed));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(today, AccountState.Closed));
    }

    [Test]
    public async Task Only_a_closing_is_refused_for_it_and_only_when_nothing_else_stands_in_its_way()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        await OnDay(3);
        await Posted(Credit(account, NzdOf(100m), cash, valueDate: Day(1)));

        Assert.That(await ChangeState(account, AccountState.Closed), Is.EqualTo(NoChange(new RestraintRefusal.BalanceNotZero(NzdOf(100m)))));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));
        await Changed(AccountState.Dormant, AccountState.Open, ChangeState(account, AccountState.Open));
        await Posted(Debit(account, NzdOf(100m), cash));
        Assert.That(await ChangeState(account, AccountState.Closed), Is.EqualTo(BackDatedOn(3)));
    }

    [Test]
    public async Task A_closing_waits_for_a_back_dated_debit_that_is_not_committed_and_then_finds_it()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        await Posted(Credit(account, NzdOf(100m), cash));
        await OnDay(3);
        Task<AccountPostingOutcome> debit;
        Task<ChangeAccountStateOutcome> closing;
        await using (var held = await HeldBalance.AfterThePosting(Database, account))
        {
            debit = Debit(account, NzdOf(100m), cash, lockTimeout: Patient, valueDate: Day(2));
            await held.UntilWaiting(1, debit);
            closing = ChangeState(account, AccountState.Closed, lockTimeout: Patient);
            await held.UntilWaiting(2, debit, closing);
        }

        Assert.That(await debit, Is.InstanceOf<AccountPostingOutcome.Posted>());
        Assert.That(await closing, Is.EqualTo(BackDatedOn(3)));
        Assert.That((await StateOf(account), (await MoneyOf(account)).Kept), Is.EqualTo(((AccountState?)AccountState.Open, 0m)));
    }

    [Test]
    public async Task A_back_dated_credit_waits_for_a_closing_that_is_not_committed_and_then_finds_the_account_closed()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        await OnDay(3);
        Task<ChangeAccountStateOutcome> closing;
        Task<AccountPostingOutcome> credit;
        await using (var held = await HeldBalance.AfterThePosting(Database, account))
        {
            closing = ChangeState(account, AccountState.Closed, lockTimeout: Patient);
            await held.UntilWaiting(1, closing);
            credit = Credit(account, NzdOf(50m), cash, lockTimeout: Patient, valueDate: Day(2));
            await held.UntilWaiting(2, closing, credit);
        }

        Assert.That(await closing, Is.EqualTo(new ChangeAccountStateOutcome.Changed(AccountState.Open, AccountState.Closed)));
        Assert.That(await credit, Is.EqualTo(Refused(new AccountPostingRefusal.AccountClosed(account))));
        Assert.That((await StateOf(account), (await MoneyOf(account)).Kept), Is.EqualTo(((AccountState?)AccountState.Closed, 0m)));
    }

    /// <summary>What a closing is told on a day of the core on which a back-dated posting was booked to the account.</summary>
    private static ChangeAccountStateOutcome BackDatedOn(int day) => NoChange(new RestraintRefusal.BackDatedToday(Day(day)));
}
