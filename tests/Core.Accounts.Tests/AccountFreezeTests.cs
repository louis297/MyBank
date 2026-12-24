using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL5 R6, R9, R13 to R15 and R21: placing an account freeze, and lifting it.</summary>
public sealed class AccountFreezeTests : RestraintFixture
{
    private static readonly AccountFreezeId Nobodys = AccountFreezeId.Of(long.MaxValue);

    [Test]
    public async Task An_account_freeze_is_written_with_what_was_asked_and_the_account_names_it()
    {
        await OnTheSharedDatabase();
        var (request, account) = (NewRequest(), await AccountWith(NzdOf(100m)));

        var id = await Placed(PlaceFreeze(account, FreezeBlocks.Debits, request, "Order of a court, file 17"));

        var row = (await Freezes(account)).Single();
        Assert.That((row.AccountFreezeId, row.Blocks, row.Reason, row.PlacedOn), Is.EqualTo((id.Value, FreezeBlocks.Debits, "Order of a court, file 17", Today)));
        Assert.That((row.PlacedBy, row.PlacedAt, row.RequestId), Is.EqualTo(("local", Afternoon, request.Value)));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(100m), 1).WithFreeze(new AccountFreezeInPlace(id, FreezeBlocks.Debits))));
        Assert.That(
            (await ReadAccount(account))?.Freeze,
            Is.EqualTo(new AccountFreeze(id, FreezeBlocks.Debits, StatedReason.Of("Order of a court, file 17"), Today, "local", Afternoon)));
    }

    [Test]
    public async Task A_lifting_is_a_row_of_its_own_and_the_account_names_no_freeze_afterwards()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(100m));
        var id = await Placed(PlaceFreeze(account));

        await Lifted(LiftFreeze(id, "The order was withdrawn"));

        var row = (await LiftingOf(id))!;
        Assert.That((row.Reason, row.LiftedOn, row.LiftedBy, row.LiftedAt), Is.EqualTo(("The order was withdrawn", Today, "local", Afternoon)));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(100m), 1)));
        Assert.That((await ReadAccount(account))?.Freeze, Is.Null);
        Assert.That((await Freezes(account)).Single().Reason, Is.EqualTo("Test freeze"), "the account freeze is as it was");
    }

    [Test]
    public async Task An_account_freeze_is_lifted_once_and_its_lifting_stays_as_it_was()
    {
        await OnTheSharedDatabase();
        var id = await Placed(PlaceFreeze(await NewAccount()));
        await Lifted(LiftFreeze(id, "The first reason"));

        Assert.That(await LiftFreeze(id, "The first reason"), Is.EqualTo(new LiftAccountFreezeOutcome.AlreadyLifted()));
        Assert.That(await LiftFreeze(id, "Another reason", "ana"), Is.EqualTo(new LiftAccountFreezeOutcome.AlreadyLifted()));
        Assert.That(await LiftFreeze(Nobodys), Is.EqualTo(new LiftAccountFreezeOutcome.UnknownAccountFreeze()));

        var row = (await LiftingOf(id))!;
        Assert.That((row.Reason, row.LiftedBy), Is.EqualTo(("The first reason", "local")));
    }

    [TestCase(FreezeBlocks.Debits, FreezeBlocks.Debits)]
    [TestCase(FreezeBlocks.Debits, FreezeBlocks.AllActivity)]
    [TestCase(FreezeBlocks.AllActivity, FreezeBlocks.Debits)]
    [TestCase(FreezeBlocks.AllActivity, FreezeBlocks.AllActivity)]
    public async Task An_account_has_one_account_freeze_in_place_at_most(FreezeBlocks inPlace, FreezeBlocks another)
    {
        await OnTheSharedDatabase();
        var (request, account) = (NewRequest(), await NewAccount());
        var first = await Placed(PlaceFreeze(account, inPlace));

        Assert.That(await PlaceFreeze(account, another, request), Is.EqualTo(NoFreeze(new RestraintRefusal.AlreadyFrozen(first, inPlace))));
        Assert.That(await Freezes(account), Has.Count.EqualTo(1));

        await Lifted(LiftFreeze(first));
        var second = await Placed(PlaceFreeze(account, another, request));

        Assert.That(second.Value, Is.GreaterThan(first.Value));
        Assert.That((await ReadAccount(account))?.Balance.Freeze, Is.EqualTo(new AccountFreezeInPlace(second, another)));
    }

    [Test]
    public async Task A_repeat_is_told_the_account_freeze_that_it_placed_and_other_content_is_refused()
    {
        await OnTheSharedDatabase();
        var (request, account, another) = (NewRequest(), await NewAccount(), await NewAccount());
        var id = await Placed(PlaceFreeze(account, request: request));
        var entries = FreezingLog.Entries.Count;

        Assert.That(await PlaceFreeze(account, request: request, askedBy: "ana"), Is.EqualTo(new PlaceAccountFreezeOutcome.AlreadyPlaced(id)));
        await Lifted(LiftFreeze(id));
        Assert.That(await PlaceFreeze(account, request: request), Is.EqualTo(new PlaceAccountFreezeOutcome.AlreadyPlaced(id)));
        Assert.That(FreezingLog.Entries, Has.Count.EqualTo(entries), "a repeat logs nothing");
        Assert.That((await ReadAccount(account))?.Freeze, Is.Null, "a repeat freezes nothing again");

        Assert.That(await PlaceFreeze(another, request: request), Is.EqualTo(new PlaceAccountFreezeOutcome.RequestIdReused()));
        Assert.That(await PlaceFreeze(account, FreezeBlocks.AllActivity, request), Is.EqualTo(new PlaceAccountFreezeOutcome.RequestIdReused()));
        Assert.That(await PlaceFreeze(account, request: request, reason: "Another reason"), Is.EqualTo(new PlaceAccountFreezeOutcome.RequestIdReused()));
        Assert.That(FreezingLog.Entries.Skip(entries).Select(entry => (entry.Level, entry.Message)), Is.EqualTo(Enumerable.Repeat(
            (LogLevel.Warning, $"local sent the request id {request} again, to place an account freeze. It placed one with other content."), 3)));
        Assert.That(((await Freezes(account)).Count, (await Freezes(another)).Count), Is.EqualTo((1, 0)));
    }

    [Test]
    public async Task An_account_that_nobody_has_is_not_frozen()
    {
        await OnTheSharedDatabase();
        var nobodys = AccountNumber.Of($"{(await NewAccount()).Value[..^3]}001");

        Assert.That(await PlaceFreeze(nobodys), Is.EqualTo(NoFreeze(new RestraintRefusal.UnknownAccount(nobodys))));
    }

    [Test]
    public async Task The_holds_of_an_account_stay_in_place_when_it_is_frozen_and_when_the_freeze_is_lifted()
    {
        await OnTheSharedDatabase();
        var account = await AccountWithHold(100m, 30m);

        var id = await Placed(PlaceFreeze(account, FreezeBlocks.AllActivity));
        Assert.That(await MoneyOf(account), Is.EqualTo((100m, 30m, 70m)));

        await Lifted(LiftFreeze(id));
        Assert.That(await MoneyOf(account), Is.EqualTo((100m, 30m, 70m)));
    }

    [Test]
    public async Task While_the_core_takes_no_business_nothing_is_frozen_and_nothing_is_lifted()
    {
        await InFastForward();
        var (request, account, another) = (NewRequest(), await NewAccount(), await NewAccount());
        var inPlace = await Placed(PlaceFreeze(account, request: request));
        var gone = await Placed(PlaceFreeze(another));
        await Lifted(LiftFreeze(gone));
        await StartAlone();

        Assert.That(await PlaceFreeze(another), Is.EqualTo(new PlaceAccountFreezeOutcome.TryAgainLater()));
        Assert.That(await PlaceFreeze(account, request: request), Is.EqualTo(new PlaceAccountFreezeOutcome.AlreadyPlaced(inPlace)));
        Assert.That(await LiftFreeze(inPlace), Is.EqualTo(new LiftAccountFreezeOutcome.TryAgainLater()));
        Assert.That(await LiftFreeze(gone), Is.EqualTo(new LiftAccountFreezeOutcome.AlreadyLifted()));
        Assert.That(await LiftFreeze(Nobodys), Is.EqualTo(new LiftAccountFreezeOutcome.UnknownAccountFreeze()));
        Assert.That((await ReadAccount(account))?.Freeze?.Id, Is.EqualTo(inPlace));
        Assert.That((await ReadAccount(another))?.Freeze, Is.Null);
    }

    [Test]
    public async Task An_account_freeze_and_its_lifting_each_have_the_business_date_on_which_they_were_made()
    {
        await InFastForward();
        var account = await NewAccount();
        await OnDay(2);
        var id = await Placed(PlaceFreeze(account));
        await OnDay(4);

        await Lifted(LiftFreeze(id));

        Assert.That(((await Freezes(account)).Single().PlacedOn, (await LiftingOf(id))!.LiftedOn), Is.EqualTo((Day(2), Day(4))));
    }

    [Test]
    public async Task An_account_freeze_and_a_lifting_that_do_not_get_the_lock_are_to_be_tried_again_later()
    {
        await OnTheSharedDatabase();
        var (account, frozen) = (await NewAccount(), await NewAccount());
        var id = await Placed(PlaceFreeze(frozen));
        await using (await HeldBalance.AsAPosting(Database, account))
        await using (await HeldBalance.AsAPosting(Database, frozen))
        {
            Assert.That(await PlaceFreeze(account, lockTimeout: Brief), Is.EqualTo(new PlaceAccountFreezeOutcome.TryAgainLater()));
            Assert.That(await LiftFreeze(id, lockTimeout: Brief), Is.EqualTo(new LiftAccountFreezeOutcome.TryAgainLater()));
        }

        Assert.That(await Freezes(account), Is.Empty);
        Assert.That(await LiftingOf(id), Is.Null);
    }

    [Test]
    public async Task Of_two_account_freezes_at_once_one_is_placed_and_the_other_is_told_which()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();

        var (one, other) = await BothAtOnce(account, Ask, Ask);

        var id = AccountFreezeId.Of((await Freezes(account)).Single().AccountFreezeId);
        Assert.That(new[] { one, other }, Is.EquivalentTo(new[] { new PlaceAccountFreezeOutcome.Placed(id), NoFreeze(new RestraintRefusal.AlreadyFrozen(id, FreezeBlocks.Debits)) }));

        Task<PlaceAccountFreezeOutcome> Ask() => PlaceFreeze(account, lockTimeout: Patient);
    }

    [Test]
    public async Task Of_two_at_once_under_one_request_id_one_places_the_account_freeze_and_the_other_is_told_so()
    {
        await OnTheSharedDatabase();
        var (request, account) = (NewRequest(), await NewAccount());

        var (one, other) = await BothAtOnce(account, Ask, Ask);

        var id = AccountFreezeId.Of((await Freezes(account)).Single().AccountFreezeId);
        Assert.That(new[] { one, other }, Is.EquivalentTo(new PlaceAccountFreezeOutcome[] { new PlaceAccountFreezeOutcome.Placed(id), new PlaceAccountFreezeOutcome.AlreadyPlaced(id) }));

        Task<PlaceAccountFreezeOutcome> Ask() => PlaceFreeze(account, request: request, lockTimeout: Patient);
    }

    [Test]
    public async Task Of_two_liftings_of_one_account_freeze_at_once_one_lifts_it()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();
        var id = await Placed(PlaceFreeze(account));

        var (one, other) = await BothAtOnce(account, Ask, Ask);

        Assert.That(new[] { one, other }, Is.EquivalentTo(new LiftAccountFreezeOutcome[] { new LiftAccountFreezeOutcome.Lifted(), new LiftAccountFreezeOutcome.AlreadyLifted() }));

        Task<LiftAccountFreezeOutcome> Ask() => LiftFreeze(id, lockTimeout: Patient);
    }

    [Test]
    public async Task Of_an_account_freeze_and_a_debit_at_once_the_debit_is_first_or_it_is_refused()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await AccountWith(NzdOf(100m)));

        var (freeze, debit) = await BothAtOnce(account, () => PlaceFreeze(account, lockTimeout: Patient), () => Debit(account, NzdOf(60m), cash, lockTimeout: Patient));

        var id = await Placed(Task.FromResult(freeze));
        Assert.That(debit, Is.InstanceOf<AccountPostingOutcome.Posted>().Or.EqualTo(Refused(new AccountPostingRefusal.AccountFrozen(account, id, FreezeBlocks.Debits))));
        Assert.That((await MoneyOf(account)).Kept, Is.EqualTo(debit is AccountPostingOutcome.Posted ? 40m : 100m));
    }

    [Test]
    public async Task An_account_freeze_its_lifting_and_the_refusals_are_each_logged_once_with_no_stated_reason()
    {
        await OnTheSharedDatabase();
        var (first, second, account) = (NewRequest(), NewRequest(), await NewAccount());

        var id = await Placed(PlaceFreeze(account, FreezeBlocks.AllActivity, first, "Ask Aroha"));
        await PlaceFreeze(account, FreezeBlocks.Debits, second, "Ask Aroha");
        await Lifted(LiftFreeze(id, "Ask Aroha"));
        await LiftFreeze(id, "Ask Aroha");
        await LiftFreeze(Nobodys, "Ask Aroha");

        Assert.That(FreezingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Placed the account freeze {id} on the account {account}, which blocks allActivity, for the request {first}, which local sent."),
            (LogLevel.Information, $"Refused to place an account freeze for the request {second}: alreadyFrozen."),
        }));
        Assert.That(LiftingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Lifted the account freeze {id} on the account {account}, which local asked for."),
            (LogLevel.Information, $"Refused to lift the account freeze {Nobodys}: unknownAccountFreeze."),
        }));
    }
}
