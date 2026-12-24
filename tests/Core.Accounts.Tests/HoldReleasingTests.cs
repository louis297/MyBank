using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Tests.Support;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL5 R6, R9, R12 and R21: releasing a hold.</summary>
public sealed class HoldReleasingTests : RestraintFixture
{
    private static readonly HoldId Nobodys = HoldId.Of(long.MaxValue);

    [Test]
    public async Task A_release_is_a_row_of_its_own_and_gives_the_money_back()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(500m));
        var id = await Placed(PlaceHold(account, NzdOf(120m)));

        await Released(ReleaseHold(id, "Cheque 000117 was paid"));

        var row = (await ReleaseOf(id))!;
        Assert.That((row.Reason, row.ReleasedOn, row.ReleasedBy, row.ReleasedAt), Is.EqualTo(("Cheque 000117 was paid", Today, "local", Afternoon)));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(500m), 1)));
        Assert.That(await MoneyOf(account), Is.EqualTo((500m, 0m, 500m)));
        var hold = (await Holds(account)).Single();
        Assert.That((hold.HoldId, hold.Amount, hold.Reason), Is.EqualTo((id.Value, NzdOf(120m), "Test hold")), "the hold is as it was");
    }

    [Test]
    public async Task The_release_of_one_of_two_holds_leaves_the_other_in_place()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(500m));
        var (first, second) = (await Placed(PlaceHold(account, NzdOf(120m))), await Placed(PlaceHold(account, NzdOf(80m))));

        await Released(ReleaseHold(first));

        Assert.That(await MoneyOf(account), Is.EqualTo((500m, 80m, 420m)));
        Assert.That(await ReleaseOf(second), Is.Null);
    }

    [Test]
    public async Task A_hold_is_released_once_and_its_release_stays_as_it_was()
    {
        await OnTheSharedDatabase();
        var (request, account) = (NewRequest(), await AccountWith(NzdOf(500m)));
        var (id, _) = (await Placed(PlaceHold(account, NzdOf(120m), request)), await Placed(PlaceHold(account, NzdOf(80m))));
        await Released(ReleaseHold(id, "The first reason"));

        Assert.That(await ReleaseHold(id, "The first reason"), Is.EqualTo(new ReleaseHoldOutcome.AlreadyReleased()));
        Assert.That(await ReleaseHold(id, "Another reason", "ana"), Is.EqualTo(new ReleaseHoldOutcome.AlreadyReleased()));

        var row = (await ReleaseOf(id))!;
        Assert.That((row.Reason, row.ReleasedBy), Is.EqualTo(("The first reason", "local")));
        Assert.That(await MoneyOf(account), Is.EqualTo((500m, 80m, 420m)));

        Assert.That(await PlaceHold(account, NzdOf(120m), request), Is.EqualTo(new PlaceHoldOutcome.AlreadyPlaced(id)), "the request placed it, whatever has become of it");
        Assert.That(await MoneyOf(account), Is.EqualTo((500m, 80m, 420m)));
    }

    [Test]
    public async Task An_id_that_no_hold_has_is_told_so()
    {
        await OnTheSharedDatabase();

        Assert.That(await ReleaseHold(Nobodys), Is.EqualTo(new ReleaseHoldOutcome.UnknownHold()));
    }

    [Test]
    public async Task A_release_has_the_business_date_on_which_it_was_made()
    {
        await InFastForward();
        var account = await AccountWith(NzdOf(100m));
        var id = await Placed(PlaceHold(account, NzdOf(60m)));
        await OnDay(3);

        await Released(ReleaseHold(id));

        Assert.That(((await Holds(account)).Single().PlacedOn, (await ReleaseOf(id))!.ReleasedOn), Is.EqualTo((Day(1), Day(3))));
    }

    [Test]
    public async Task While_the_core_takes_no_business_a_hold_in_place_stays_so()
    {
        await InFastForward();
        var account = await AccountWith(NzdOf(100m));
        var (gone, inPlace) = (await Placed(PlaceHold(account, NzdOf(10m))), await Placed(PlaceHold(account, NzdOf(60m))));
        await Released(ReleaseHold(gone));
        await StartAlone();

        Assert.That(await ReleaseHold(inPlace), Is.EqualTo(new ReleaseHoldOutcome.TryAgainLater()));
        Assert.That(await ReleaseHold(gone), Is.EqualTo(new ReleaseHoldOutcome.AlreadyReleased()));
        Assert.That(await ReleaseHold(Nobodys), Is.EqualTo(new ReleaseHoldOutcome.UnknownHold()));
        Assert.That(await MoneyOf(account), Is.EqualTo((100m, 60m, 40m)));
    }

    [Test]
    public async Task Of_two_releases_of_one_hold_at_once_one_releases_it()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(100m));
        var (id, _) = (await Placed(PlaceHold(account, NzdOf(60m))), await Placed(PlaceHold(account, NzdOf(30m))));

        var (one, other) = await BothAtOnce(account, Ask, Ask);

        Assert.That(new[] { one, other }, Is.EquivalentTo(new ReleaseHoldOutcome[] { new ReleaseHoldOutcome.Released(), new ReleaseHoldOutcome.AlreadyReleased() }));
        Assert.That(await MoneyOf(account), Is.EqualTo((100m, 30m, 70m)));

        Task<ReleaseHoldOutcome> Ask() => ReleaseHold(id, lockTimeout: Patient);
    }

    [Test]
    public async Task A_release_that_does_not_get_the_lock_is_to_be_tried_again_later()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(100m));
        var id = await Placed(PlaceHold(account, NzdOf(60m)));
        await using (await HeldBalance.AsAPosting(Database, account))
        {
            Assert.That(await ReleaseHold(id, lockTimeout: Brief), Is.EqualTo(new ReleaseHoldOutcome.TryAgainLater()));
        }

        Assert.That(await ReleaseOf(id), Is.Null);
        Assert.That(await MoneyOf(account), Is.EqualTo((100m, 60m, 40m)));
    }

    [Test]
    public async Task A_debit_that_was_refused_goes_through_once_the_hold_is_released()
    {
        await OnTheSharedDatabase();
        var (cash, account, reference) = (await Cash(), await AccountWith(NzdOf(500m)), NewReference());
        var id = await Placed(PlaceHold(account, NzdOf(120m)));
        Assert.That(await Debit(account, NzdOf(400m), cash, reference), Is.EqualTo(Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(380m)))));

        await Released(ReleaseHold(id));

        await Posted(Debit(account, NzdOf(400m), cash, reference));
        Assert.That(await MoneyOf(account), Is.EqualTo((100m, 0m, 100m)));
    }

    [Test]
    public async Task The_release_of_a_hold_that_is_no_longer_covered_makes_the_account_whole()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        var credit = await Posted(Credit(account, NzdOf(100m), cash));
        var id = await Placed(PlaceHold(account, NzdOf(100m)));
        await Posted(Reverse(credit.Id));

        await Released(ReleaseHold(id));

        Assert.That(await MoneyOf(account), Is.EqualTo((0m, 0m, 0m)));
    }

    [Test]
    public async Task A_release_and_an_unknown_hold_are_each_logged_once_with_no_stated_reason()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(100m));
        var id = await Placed(PlaceHold(account, NzdOf(98.76m)));

        await Released(ReleaseHold(id, "Ask Aroha"));
        await ReleaseHold(id, "Ask Aroha");
        await ReleaseHold(Nobodys, "Ask Aroha");

        Assert.That(ReleasingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Released the hold {id} on the account {account}, which local asked for."),
            (LogLevel.Information, $"Refused to release the hold {Nobodys}: unknownHold."),
        }));
    }
}
