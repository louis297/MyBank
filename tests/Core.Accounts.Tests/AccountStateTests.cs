using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL5 R6, R7, R9, R11, R14, R16, R17 and R21: changing the state of an account, and what a dormant account takes.</summary>
public sealed class AccountStateTests : RestraintFixture
{
    [Test]
    public async Task A_change_of_state_is_written_with_what_was_asked_and_the_account_is_in_the_other_state()
    {
        await OnTheSharedDatabase();
        var (request, account) = (NewRequest(), await AccountWith(NzdOf(100m)));

        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant, request, "No activity since 2024"));

        var row = (await Changes(account)).Single();
        Assert.That((row.FromState, row.ToState, row.Reason, row.ChangedOn), Is.EqualTo((AccountState.Open, AccountState.Dormant, "No activity since 2024", Today)));
        Assert.That((row.ChangedBy, row.ChangedAt, row.RequestId), Is.EqualTo(("local", Afternoon, request.Value)));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(100m), 1).InState(AccountState.Dormant, BusinessDateNow)));
        Assert.That(await StateOf(account), Is.EqualTo(AccountState.Dormant));
    }

    [Test]
    public async Task A_value_date_before_the_opening_is_the_reason_whatever_the_account_is_and_whatever_it_holds()
    {
        await InFastForward();
        var cash = await Cash();
        await OnDay(2);
        var (open, frozen, dormant, closed) = (await AccountWith(NzdOf(10m)), await AccountWith(NzdOf(10m)), await AccountWith(NzdOf(10m)), await NewAccount());
        await Placed(PlaceFreeze(frozen));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(dormant, AccountState.Dormant));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(closed, AccountState.Closed));
        await OnDay(3);

        foreach (var account in new[] { open, frozen, dormant, closed })
        {
            await Refuses(
                Refused(new AccountPostingRefusal.ValueDateBeforeOpening(account, Day(2))), reference => Debit(account, NzdOf(500m), cash, reference, valueDate: Day(1)), account);
        }
    }

    [Test]
    public async Task Money_comes_into_a_dormant_account_and_none_leaves_it()
    {
        await OnTheSharedDatabase();
        var (cash, account, another) = (await Cash(), await NewAccount(), await AccountWith(NzdOf(100m)));
        var credit = await Posted(Credit(account, NzdOf(100m), cash));
        var hold = await Placed(PlaceHold(account, NzdOf(20m)));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));
        var dormant = Refused(new AccountPostingRefusal.AccountDormant(account));

        await Refuses(dormant, reference => Debit(account, NzdOf(10m), cash, reference), account);
        await Refuses(dormant, reference => Transfer(account, another, NzdOf(10m), reference), account, another);
        Assert.That(await PlaceHold(account, NzdOf(10m)), Is.EqualTo(NoHold(new RestraintRefusal.AccountDormant(account))));

        await Posted(Credit(account, NzdOf(50m), cash));
        await Posted(Transfer(another, account, NzdOf(10m)));
        await Posted(Reverse(credit.Id));
        await Released(ReleaseHold(hold));
        await Lifted(LiftFreeze(await Placed(PlaceFreeze(account))));
        Assert.That(await MoneyOf(account), Is.EqualTo((60m, 0m, 60m)));
        Assert.That(await StateOf(account), Is.EqualTo(AccountState.Dormant), "no posting makes it open");
    }

    [Test]
    public async Task A_debit_that_was_refused_goes_through_once_the_account_is_open_again()
    {
        await OnTheSharedDatabase();
        var (cash, account, reference) = (await Cash(), await AccountWith(NzdOf(100m)), NewReference());
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));
        Assert.That(await Debit(account, NzdOf(10m), cash, reference), Is.EqualTo(Refused(new AccountPostingRefusal.AccountDormant(account))));

        await Changed(AccountState.Dormant, AccountState.Open, ChangeState(account, AccountState.Open));

        await Posted(Debit(account, NzdOf(10m), cash, reference));
    }

    [Test]
    public async Task Only_an_account_that_holds_nothing_and_that_nothing_restrains_is_closed()
    {
        await OnTheSharedDatabase();

        await NotClosed(await AccountWith(NzdOf(140m)), new RestraintRefusal.BalanceNotZero(NzdOf(140m)));
        await NotClosed(await AccountBelowZero(80m), new RestraintRefusal.BalanceNotZero(NzdOf(-80m)));
        var held = await AccountWithHold(100m, 100m);
        await NotClosed(held, new RestraintRefusal.HoldsInPlace(NzdOf(100m)));
        var freeze = await Placed(PlaceFreeze(held));
        await NotClosed(held, new RestraintRefusal.AccountFrozen(held, freeze, FreezeBlocks.Debits));
        var empty = await NewAccount();
        var another = await Placed(PlaceFreeze(empty, FreezeBlocks.AllActivity));
        await NotClosed(empty, new RestraintRefusal.AccountFrozen(empty, another, FreezeBlocks.AllActivity));
    }

    [TestCase(AccountState.Open)]
    [TestCase(AccountState.Dormant)]
    public async Task An_empty_account_is_closed_from_either_state(AccountState from)
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();
        if (from == AccountState.Dormant)
        {
            await Changed(AccountState.Open, from, ChangeState(account, from));
        }

        await Changed(from, AccountState.Closed, ChangeState(account, AccountState.Closed));

        Assert.That(await BalanceRow(account), Is.EqualTo(HoldsNothing().InState(AccountState.Closed, BusinessDateNow)));
    }

    [Test]
    public async Task An_account_in_the_state_that_is_asked_for_is_left_as_it_is()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();
        Assert.That(await ChangeState(account, AccountState.Open), Is.EqualTo(NoChange(new RestraintRefusal.SameState(AccountState.Open))));

        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));

        Assert.That(await ChangeState(account, AccountState.Dormant), Is.EqualTo(NoChange(new RestraintRefusal.SameState(AccountState.Dormant))));
        Assert.That(await Changes(account), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_repeat_is_told_the_change_that_it_made_and_other_content_is_refused()
    {
        await OnTheSharedDatabase();
        var (request, account, another) = (NewRequest(), await NewAccount(), await NewAccount());
        var changed = new ChangeAccountStateOutcome.AlreadyChanged(AccountState.Open, AccountState.Dormant);
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant, request));
        var entries = ChangingLog.Entries.Count;

        Assert.That(await ChangeState(account, AccountState.Dormant, request, askedBy: "ana"), Is.EqualTo(changed));
        Assert.That(ChangingLog.Entries, Has.Count.EqualTo(entries), "a repeat logs nothing");
        await Changed(AccountState.Dormant, AccountState.Open, ChangeState(account, AccountState.Open));
        Assert.That(await ChangeState(account, AccountState.Dormant, request), Is.EqualTo(changed));
        Assert.That(await StateOf(account), Is.EqualTo(AccountState.Open), "a repeat changes nothing again");

        entries = ChangingLog.Entries.Count;
        Assert.That(await ChangeState(another, AccountState.Dormant, request), Is.EqualTo(new ChangeAccountStateOutcome.RequestIdReused()));
        Assert.That(await ChangeState(account, AccountState.Closed, request), Is.EqualTo(new ChangeAccountStateOutcome.RequestIdReused()));
        Assert.That(await ChangeState(account, AccountState.Dormant, request, "Another reason"), Is.EqualTo(new ChangeAccountStateOutcome.RequestIdReused()));
        Assert.That(ChangingLog.Entries.Skip(entries).Select(entry => (entry.Level, entry.Message)), Is.EqualTo(Enumerable.Repeat(
            (LogLevel.Warning, $"local sent the request id {request} again, to change the state of an account. It made a change with other content."), 3)));
        Assert.That(((await Changes(account)).Count, (await Changes(another)).Count), Is.EqualTo((2, 0)));
    }

    [Test]
    public async Task A_closing_that_was_refused_goes_through_under_its_request_id_once_the_account_is_empty()
    {
        await OnTheSharedDatabase();
        var (cash, request, account) = (await Cash(), NewRequest(), await AccountWith(NzdOf(100m)));
        Assert.That(await ChangeState(account, AccountState.Closed, request), Is.EqualTo(NoChange(new RestraintRefusal.BalanceNotZero(NzdOf(100m)))));
        await Posted(Debit(account, NzdOf(100m), cash));

        await Changed(AccountState.Open, AccountState.Closed, ChangeState(account, AccountState.Closed, request));
    }

    [Test]
    public async Task Each_change_begins_where_the_one_before_it_ended()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();
        AccountState[] states = [AccountState.Open, AccountState.Dormant, AccountState.Open, AccountState.Dormant, AccountState.Closed];

        foreach (var (from, to) in states.Zip(states.Skip(1)))
        {
            await Changed(from, to, ChangeState(account, to));
        }

        Assert.That((await Changes(account)).Select(row => (row.FromState, row.ToState)), Is.EqualTo(states.Zip(states.Skip(1))));
    }

    [Test]
    public async Task An_account_that_nobody_has_changes_no_state()
    {
        await OnTheSharedDatabase();
        var nobodys = AccountNumber.Of($"{(await NewAccount()).Value[..^3]}001");

        Assert.That(await ChangeState(nobodys, AccountState.Dormant), Is.EqualTo(NoChange(new RestraintRefusal.UnknownAccount(nobodys))));
    }

    [Test]
    public async Task While_the_core_takes_no_business_no_state_changes()
    {
        await InFastForward();
        var (request, account) = (NewRequest(), await NewAccount());
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant, request));
        await StartAlone();

        Assert.That(await ChangeState(account, AccountState.Open), Is.EqualTo(new ChangeAccountStateOutcome.TryAgainLater()));
        Assert.That(
            await ChangeState(account, AccountState.Dormant, request), Is.EqualTo(new ChangeAccountStateOutcome.AlreadyChanged(AccountState.Open, AccountState.Dormant)));
        Assert.That(await StateOf(account), Is.EqualTo(AccountState.Dormant));
    }

    [Test]
    public async Task A_change_that_does_not_get_the_lock_is_to_be_tried_again_later()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();
        await using (await HeldBalance.AsAPosting(Database, account))
        {
            Assert.That(await ChangeState(account, AccountState.Dormant, lockTimeout: Brief), Is.EqualTo(new ChangeAccountStateOutcome.TryAgainLater()));
        }

        Assert.That(await Changes(account), Is.Empty);
    }

    [Test]
    public async Task Of_a_closing_and_a_credit_at_once_one_is_refused_and_no_closed_account_holds_money()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());

        var (closing, credit) = await BothAtOnce(
            account, () => ChangeState(account, AccountState.Closed, lockTimeout: Patient), () => Credit(account, NzdOf(50m), cash, lockTimeout: Patient));

        if (credit is AccountPostingOutcome.Posted)
        {
            Assert.That(closing, Is.EqualTo(NoChange(new RestraintRefusal.BalanceNotZero(NzdOf(50m)))));
            Assert.That((await StateOf(account), (await MoneyOf(account)).Kept), Is.EqualTo(((AccountState?)AccountState.Open, 50m)));
        }
        else
        {
            Assert.That(closing, Is.EqualTo(new ChangeAccountStateOutcome.Changed(AccountState.Open, AccountState.Closed)));
            Assert.That(credit, Is.EqualTo(Refused(new AccountPostingRefusal.AccountClosed(account))));
            Assert.That((await StateOf(account), (await MoneyOf(account)).Kept), Is.EqualTo(((AccountState?)AccountState.Closed, 0m)));
        }
    }

    [Test]
    public async Task Of_two_at_once_under_one_request_id_one_changes_the_state_and_the_other_is_told_so()
    {
        await OnTheSharedDatabase();
        var (request, account) = (NewRequest(), await NewAccount());

        var (one, other) = await BothAtOnce(account, Ask, Ask);

        Assert.That(new[] { one, other }, Is.EquivalentTo(new ChangeAccountStateOutcome[]
        {
            new ChangeAccountStateOutcome.Changed(AccountState.Open, AccountState.Dormant), new ChangeAccountStateOutcome.AlreadyChanged(AccountState.Open, AccountState.Dormant),
        }));

        Task<ChangeAccountStateOutcome> Ask() => ChangeState(account, AccountState.Dormant, request, lockTimeout: Patient);
    }

    [Test]
    public async Task A_change_and_a_refusal_are_each_logged_once_with_no_stated_reason_and_no_money()
    {
        await OnTheSharedDatabase();
        var (first, second, account) = (NewRequest(), NewRequest(), await AccountWith(NzdOf(98.76m)));

        await ChangeState(account, AccountState.Dormant, first, "Ask Aroha");
        await ChangeState(account, AccountState.Closed, second, "Ask Aroha");

        Assert.That(ChangingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Changed the state of the account {account} from open to dormant, for the request {first}, which local sent."),
            (LogLevel.Information, $"Refused to change the state of an account for the request {second}: balanceNotZero."),
        }));
    }

    /// <summary>Holds that the account is not closed, for this reason, and is left as it was.</summary>
    private async Task NotClosed(AccountNumber account, RestraintRefusal reason)
    {
        var (changes, before) = ((await Changes(account)).Count, await BalanceRow(account));

        Assert.That(await ChangeState(account, AccountState.Closed), Is.EqualTo(NoChange(reason)));

        Assert.That(await Changes(account), Has.Count.EqualTo(changes));
        Assert.That(await BalanceRow(account), Is.EqualTo(before));
    }
}
