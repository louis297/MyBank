using Microsoft.EntityFrameworkCore;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>What the tests that restrain an account share (CL5): the use cases, and what they left on the account.</summary>
public abstract class RestraintFixture : AccountPostingFixture
{
    protected ListLogger<HoldPlacing> PlacingLog { get; } = new();

    protected ListLogger<HoldReleasing> ReleasingLog { get; } = new();

    protected ListLogger<AccountFreezePlacing> FreezingLog { get; } = new();

    protected ListLogger<AccountFreezeLifting> LiftingLog { get; } = new();

    protected ListLogger<AccountStateChanging> ChangingLog { get; } = new();

    /// <summary>Places a hold, as <c>local</c>, under a new request id unless one is given.</summary>
    protected Task<PlaceHoldOutcome> PlaceHold(
        AccountNumber account, Money money, RequestId? request = null, string reason = "Test hold", string askedBy = "local", TimeSpan? lockTimeout = null, TimeProvider? time = null) =>
        new HoldPlacing(Transactions(lockTimeout), Taking, time ?? Clock, PlacingLog).Place(
            request ?? NewRequest(), account, money, StatedReason.Of(reason), AskedBy.Of(askedBy), CancellationToken.None);

    /// <summary>Holds that a hold was placed, and gives its hold id.</summary>
    protected static async Task<HoldId> Placed(Task<PlaceHoldOutcome> asked)
    {
        var outcome = await asked;
        Assert.That(outcome, Is.InstanceOf<PlaceHoldOutcome.Placed>());
        return ((PlaceHoldOutcome.Placed)outcome).Id;
    }

    /// <summary>Releases a hold, as <c>local</c>.</summary>
    protected Task<ReleaseHoldOutcome> ReleaseHold(HoldId hold, string reason = "Test release", string askedBy = "local", TimeSpan? lockTimeout = null) =>
        new HoldReleasing(Transactions(lockTimeout), Taking, Clock, ReleasingLog).Release(hold, StatedReason.Of(reason), AskedBy.Of(askedBy), CancellationToken.None);

    /// <summary>Holds that a hold was released.</summary>
    protected static async Task Released(Task<ReleaseHoldOutcome> asked) => Assert.That(await asked, Is.EqualTo(new ReleaseHoldOutcome.Released()));

    protected static PlaceHoldOutcome NoHold(RestraintRefusal reason) => new PlaceHoldOutcome.Refused(reason);

    /// <summary>Places an account freeze, as <c>local</c>, under a new request id unless one is given.</summary>
    protected Task<PlaceAccountFreezeOutcome> PlaceFreeze(
        AccountNumber account,
        FreezeBlocks blocks = FreezeBlocks.Debits,
        RequestId? request = null,
        string reason = "Test freeze",
        string askedBy = "local",
        TimeSpan? lockTimeout = null) =>
        new AccountFreezePlacing(Transactions(lockTimeout), Taking, Clock, FreezingLog).Place(
            request ?? NewRequest(), account, blocks, StatedReason.Of(reason), AskedBy.Of(askedBy), CancellationToken.None);

    /// <summary>Holds that an account freeze was placed, and gives its account freeze id.</summary>
    protected static async Task<AccountFreezeId> Placed(Task<PlaceAccountFreezeOutcome> asked)
    {
        var outcome = await asked;
        Assert.That(outcome, Is.InstanceOf<PlaceAccountFreezeOutcome.Placed>());
        return ((PlaceAccountFreezeOutcome.Placed)outcome).Id;
    }

    protected static PlaceAccountFreezeOutcome NoFreeze(RestraintRefusal reason) => new PlaceAccountFreezeOutcome.Refused(reason);

    /// <summary>Lifts an account freeze, as <c>local</c>.</summary>
    protected Task<LiftAccountFreezeOutcome> LiftFreeze(AccountFreezeId freeze, string reason = "Test lifting", string askedBy = "local", TimeSpan? lockTimeout = null) =>
        new AccountFreezeLifting(Transactions(lockTimeout), Taking, Clock, LiftingLog).Lift(freeze, StatedReason.Of(reason), AskedBy.Of(askedBy), CancellationToken.None);

    /// <summary>Holds that an account freeze was lifted.</summary>
    protected static async Task Lifted(Task<LiftAccountFreezeOutcome> asked) => Assert.That(await asked, Is.EqualTo(new LiftAccountFreezeOutcome.Lifted()));

    /// <summary>Changes the state of an account, as <c>local</c>, under a new request id unless one is given, in a transaction of the test.</summary>
    protected async Task<ChangeAccountStateOutcome> ChangeState(
        AccountNumber account, AccountState state, RequestId? request = null, string reason = "Test change", string askedBy = "local", TimeSpan? lockTimeout = null)
    {
        var (changing, id, asked, who) = (
            new AccountStateChanging(Taking, new BackDatedLinesReading(LedgerStore.Contexts(Database.Core)), Clock, ChangingLog), request ?? NewRequest(), new AccountStateChangeAsked(account, state, StatedReason.Of(reason)), AskedBy.Of(askedBy));
        var run = await Transactions(lockTimeout).RecordOnce((transaction, token) => changing.Change(transaction, id, asked, who, token), CancellationToken.None);
        if (run is not UseCaseOutcome<ChangeAccountStateOutcome>.Done { Value: var outcome })
        {
            return new ChangeAccountStateOutcome.TryAgainLater();
        }

        changing.Log(id, asked, who, outcome);
        return outcome;
    }

    /// <summary>Holds that an account went from one state to the other.</summary>
    protected static async Task Changed(AccountState from, AccountState to, Task<ChangeAccountStateOutcome> asked) =>
        Assert.That(await asked, Is.EqualTo(new ChangeAccountStateOutcome.Changed(from, to)));

    protected static ChangeAccountStateOutcome NoChange(RestraintRefusal reason) => new ChangeAccountStateOutcome.Refused(reason);

    /// <summary>The account id of an account, as its rows have it.</summary>
    protected async Task<long> Key(AccountNumber account) => (await IdOf(account)).Value;

    /// <summary>The rows of the holds of an account, in the order of their hold ids.</summary>
    protected async Task<IReadOnlyList<HoldRecord>> Holds(AccountNumber account)
    {
        var id = await Key(account);
        await using var context = Context();
        return await context.Holds.AsNoTracking().Where(row => row.AccountId == id).OrderBy(row => row.HoldId).ToListAsync();
    }

    /// <summary>The row of the release of a hold, or null when it has none.</summary>
    protected async Task<HoldReleaseRecord?> ReleaseOf(HoldId hold)
    {
        await using var context = Context();
        return await context.HoldReleases.AsNoTracking().SingleOrDefaultAsync(row => row.HoldId == hold.Value);
    }

    /// <summary>The rows of the account freezes of an account, in the order of their ids.</summary>
    protected async Task<IReadOnlyList<AccountFreezeRecord>> Freezes(AccountNumber account)
    {
        var id = await Key(account);
        await using var context = Context();
        return await context.AccountFreezes.AsNoTracking().Where(row => row.AccountId == id).OrderBy(row => row.AccountFreezeId).ToListAsync();
    }

    /// <summary>The row of the lifting of an account freeze, or null when it has none.</summary>
    protected async Task<AccountFreezeLiftRecord?> LiftingOf(AccountFreezeId freeze)
    {
        await using var context = Context();
        return await context.AccountFreezeLifts.AsNoTracking().SingleOrDefaultAsync(row => row.AccountFreezeId == freeze.Value);
    }

    /// <summary>The rows of the changes of state of an account, in the order of their ids.</summary>
    protected async Task<IReadOnlyList<AccountStateChangeRecord>> Changes(AccountNumber account)
    {
        var id = await Key(account);
        await using var context = Context();
        return await context.AccountStateChanges.AsNoTracking().Where(row => row.AccountId == id).OrderBy(row => row.AccountStateChangeId).ToListAsync();
    }

    /// <summary>The state of an account, as the read of it gives it.</summary>
    protected async Task<AccountState?> StateOf(AccountNumber account) => (await ReadAccount(account))?.Balance.State;

    /// <summary>What the read of an account gives of its money: its balance, its amount on hold and its available balance.</summary>
    protected async Task<(decimal Kept, decimal OnHold, decimal Available)> MoneyOf(AccountNumber account)
    {
        var balance = (await ReadAccount(account))!.Balance;
        return (balance.Kept.Amount, balance.OnHold.Amount, balance.Available.Amount);
    }

    /// <summary>Opens an account in NZD that has so much on hold, by one hold.</summary>
    protected async Task<AccountNumber> AccountWithHold(decimal kept, decimal onHold)
    {
        var account = await AccountWith(NzdOf(kept));
        await Placed(PlaceHold(account, NzdOf(onHold)));
        return account;
    }

    /// <summary>Opens an account in NZD that was credited with 100.00 and debited with it, and closes it.</summary>
    /// <returns>The account, and the credit.</returns>
    protected async Task<(AccountNumber Account, Posting Credit)> ClosedAccount(GlAccountNumber cash)
    {
        var account = await NewAccount();
        var credit = await Posted(Credit(account, NzdOf(100m), cash));
        await Posted(Debit(account, NzdOf(100m), cash));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(account, AccountState.Closed));
        return (account, credit);
    }

    /// <summary>Opens an account in NZD that the reversal of a credit left below zero by so much.</summary>
    protected async Task<AccountNumber> AccountBelowZero(decimal by)
    {
        var (cash, account) = (await Cash(), await NewAccount());
        var credit = await Posted(Credit(account, NzdOf(by), cash));
        await Posted(Debit(account, NzdOf(by), cash));
        await Posted(Reverse(credit.Id));
        return account;
    }

    /// <summary>Begins two use cases on an account, and lets them go on once both wait for its balance row.</summary>
    protected async Task<(TOne One, TOther Other)> BothAtOnce<TOne, TOther>(AccountNumber account, Func<Task<TOne>> one, Func<Task<TOther>> other)
    {
        Task<TOne> first;
        Task<TOther> second;
        await using (var held = await HeldBalance.AsAPosting(Database, account))
        {
            (first, second) = (one(), other());
            await held.UntilWaiting(2, first, second);
        }

        return (await first, await second);
    }
}
