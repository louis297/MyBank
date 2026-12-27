using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.States;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Platform.Tests.Support;
using MyBank.Testing;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R13 and R26, with R31 and R32 for them, and PE6 R8: changing the state of an account, and an account with accrued interest that is asked to close.</summary>
public sealed class StateChangingTests : InterestFixture
{
    private static readonly StateChangeOutcome Closed = Changed(AccountState.Open, AccountState.Closed);

    [Test]
    public async Task An_account_with_accrued_interest_is_not_closed()
    {
        await Start();
        var account = await AccountThatHolds(1940.71m);
        await CloseUpTo(Day(10));
        await Debit(account, 1940.71m);

        Assert.That(await AskFor(AccountState.Closed, account), Is.EqualTo(new StateChangeOutcome.AccruedInterest(Unrounded(1.746639m), NzdOf(1.75m))));

        Assert.That(await StateOf(account), Is.EqualTo(AccountState.Open));
    }

    [Test]
    public async Task Paid_off_the_cycle_and_emptied_it_is_closed_and_earns_nothing_more()
    {
        await Start(Day(29));
        var account = await AccountThatHolds(1940.71m);
        await CloseUpTo(Day(30));
        var paid = ((PayOffCycleOutcome.Paid)await PayOffCycle(account)).Payment;
        await Debit(account, 1940.90m);

        Assert.That(await AskFor(AccountState.Closed, account), Is.EqualTo(Closed));

        Assert.That(await PayOffCycle(account), Is.EqualTo(new PayOffCycleOutcome.AlreadyPaid(paid)));
        await CloseUpTo(Day(32));
        Assert.That((await AccrualsOf(account)).Select(row => row.BusinessDate), Is.EqualTo(new[] { Day(29) }));
        Assert.That(await PaidTo(account), Is.EqualTo(new[] { (Day(30), "0.19407100", 0.19m) }), "2026-12-01, on which interest is due, has closed");
        Assert.That(await PayOffCycle(account), Is.EqualTo(new PayOffCycleOutcome.AccountClosed()));
    }

    [Test]
    public async Task Accrued_interest_that_rounds_to_zero_is_left_on_a_closed_account()
    {
        await Start();
        var account = await AccountThatHolds(40m);
        await CloseUpTo(Day(2));
        await Debit(account, 40m);

        Assert.That(await AskFor(AccountState.Closed, account), Is.EqualTo(Closed));

        await CloseUpTo(Day(3));
        Assert.That(await AccruedOf(account), Is.EqualTo("0.00400000"));
    }

    [Test]
    public async Task An_account_whose_accrued_interest_is_below_zero_is_not_closed()
    {
        await Start();
        WroteWrongInterest = true;
        var account = await AccountThatHolds(0m);
        await CloseUpTo(Day(2));
        await AsTheOwner("UPDATE core.AccruedInterest SET Amount = -0.02");

        Assert.That(await AskFor(AccountState.Closed, account), Is.EqualTo(new StateChangeOutcome.AccruedInterest(Unrounded(-0.02m), NzdOf(-0.02m))));
    }

    [Test]
    public async Task What_Core_Accounts_answers_comes_through()
    {
        await Start();
        var (account, held, frozen, empty) = (await AccountThatHolds(5m), await AccountThatHolds(5m), await AccountThatHolds(0m), await AccountThatHolds(0m));
        await CloseUpTo(Day(2));
        await Hold(held, 5m);
        await Freeze(frozen);
        var nobodys = AccountNumber.Of("99-0001-0989981-000");

        Assert.That(await AskFor(AccountState.Closed, account), Is.EqualTo(Refused(new RestraintRefusal.BalanceNotZero(NzdOf(5m)))));
        Assert.That(await AskFor(AccountState.Closed, held), Is.EqualTo(Refused(new RestraintRefusal.HoldsInPlace(NzdOf(5m)))));
        Assert.That(
            await AskFor(AccountState.Closed, frozen),
            Is.InstanceOf<StateChangeOutcome.Answered>()
                .And.Property(nameof(StateChangeOutcome.Answered.Answer)).InstanceOf<ChangeAccountStateOutcome.Refused>()
                .And.Property(nameof(StateChangeOutcome.Answered.Answer)).Property(nameof(ChangeAccountStateOutcome.Refused.Reason)).InstanceOf<RestraintRefusal.AccountFrozen>());
        Assert.That(await AskFor(AccountState.Open, empty), Is.EqualTo(Refused(new RestraintRefusal.SameState(AccountState.Open))));
        foreach (var state in Enum.GetValues<AccountState>())
        {
            Assert.That(await AskFor(state, nobodys), Is.EqualTo(Refused(new RestraintRefusal.UnknownAccount(nobodys))));
        }

        var request = AccountsFixtures.RequestId();
        Assert.That(await AskFor(AccountState.Closed, empty, request), Is.EqualTo(Closed));
        Assert.That(
            await AskFor(AccountState.Closed, empty, request),
            Is.EqualTo(new StateChangeOutcome.Answered(new ChangeAccountStateOutcome.AlreadyChanged(AccountState.Open, AccountState.Closed))));
        Assert.That(
            await AskFor(AccountState.Closed, empty, request, "Another reason"), Is.EqualTo(new StateChangeOutcome.Answered(new ChangeAccountStateOutcome.RequestIdReused())));
        Assert.That(await AskFor(AccountState.Open, empty), Is.EqualTo(Refused(new RestraintRefusal.AccountClosed(empty))));
    }

    [Test]
    public async Task On_the_day_of_a_back_dated_posting_the_refusal_of_Core_Accounts_comes_through()
    {
        await Start();
        var account = await AccountThatHolds(0m);
        await CloseUpTo(Day(3));
        await Credit(account, 100m, valueDate: Day(1));
        await Debit(account, 100m);

        Assert.That(await AskFor(AccountState.Closed, account), Is.EqualTo(Refused(new RestraintRefusal.BackDatedToday(Day(3)))));
    }

    [Test]
    public async Task Only_a_closing_asks_anything_of_interest()
    {
        await Start();
        var account = await AccountThatHolds(1940.71m);
        await CloseUpTo(Day(2));

        Assert.That(await AskFor(AccountState.Dormant, account), Is.EqualTo(Changed(AccountState.Open, AccountState.Dormant)));
        Assert.That(await AskFor(AccountState.Open, account), Is.EqualTo(Changed(AccountState.Dormant, AccountState.Open)));

        Assert.That(await AccruedOf(account), Is.EqualTo("0.19407100"));
    }

    [Test]
    public async Task While_the_date_is_closing_and_while_a_lock_is_held_it_is_told_to_try_again_later()
    {
        await Start();
        var (account, another) = (await AccountThatHolds(1940.71m), await AccountThatHolds(0m));
        await CloseUpTo(Day(2));
        var later = new StateChangeOutcome.Answered(new ChangeAccountStateOutcome.TryAgainLater());
        await using (await HeldBalance.AsAPosting(Database, another))
        {
            Assert.That(await AskFor(AccountState.Closed, another, lockTimeout: Brief), Is.EqualTo(later));
        }

        await StartTheClose(Day(2));

        Assert.That(await AskFor(AccountState.Closed, account), Is.EqualTo(later), "it has accrued interest, which nothing looks at then");
        Assert.That(await AskFor(AccountState.Closed, another), Is.EqualTo(later));
    }

    /// <summary>The account has no accrued interest when the use case looks, and no close can begin and give it some before the account is closed.</summary>
    [Test]
    public async Task No_close_starts_between_the_look_at_the_interest_and_the_change()
    {
        await Start();
        var account = await AccountThatHolds(0m);
        Task<StateChangeOutcome> closing;
        Task<StartCloseOutcome> start;
        await using (var held = await HeldBalance.AsAPosting(Database, account))
        {
            closing = AskFor(AccountState.Closed, account, lockTimeout: Patient);
            await held.UntilWaiting(1, closing);
            start = ClosingThatWaits.Start(First, CancellationToken.None);
            await Locks.UntilWaiting(Database, BusinessDateLock.Name, 1);
            Assert.That((closing.IsCompleted, start.IsCompleted), Is.EqualTo((false, false)));
        }

        Assert.That(await closing, Is.EqualTo(Closed));
        Assert.That(await start, Is.InstanceOf<StartCloseOutcome.Started>());
    }

    [Test]
    public async Task What_is_logged()
    {
        await Start();
        var (account, request, another) = (await AccountThatHolds(1000m), AccountsFixtures.RequestId(), AccountsFixtures.RequestId());
        await CloseUpTo(Day(2));

        await AskFor(AccountState.Closed, account, request);
        await AskFor(AccountState.Dormant, account, another);

        Assert.That(
            StateLog.Entries.Select(entry => (entry.Level, entry.Message)),
            Is.EqualTo(new[] { (LogLevel.Information, $"Refused to close the account {account} for the request {request}: accruedInterest.") }));
        Assert.That(
            ChangingLog.Entries.Select(entry => (entry.Level, entry.Message)),
            Is.EqualTo(new[] { (LogLevel.Information, $"Changed the state of the account {account} from open to dormant, for the request {another}, which ana sent.") }));
    }

    private static StateChangeOutcome Changed(AccountState from, AccountState to) => new StateChangeOutcome.Answered(new ChangeAccountStateOutcome.Changed(from, to));

    private static StateChangeOutcome Refused(RestraintRefusal reason) => new StateChangeOutcome.Answered(new ChangeAccountStateOutcome.Refused(reason));
}
