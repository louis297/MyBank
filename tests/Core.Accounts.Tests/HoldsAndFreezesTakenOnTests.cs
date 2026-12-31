using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests;

/// <summary>MG3 R17 and R20: the holds and the account freeze that an account brings.</summary>
public sealed class HoldsAndFreezesTakenOnTests : TakingOnFixture
{
    private static readonly AccountFreezeToTakeOn OnDebits = new(FreezeBlocks.Debits, StatedReason.Of("Debits blocked where it was kept"));
    private static readonly AccountFreezeToTakeOn OnAllActivity = new(FreezeBlocks.AllActivity, StatedReason.Of("Blocked where it was kept"));

    [Test]
    public void The_request_ids_have_the_account_id_and_the_place_of_the_hold()
    {
        Assert.That(() => TakingOnRequestIds.OfAHold(AccountId.Of(57), 2).Value, Is.EqualTo("TKO-H-57-2"));
        Assert.That(() => TakingOnRequestIds.OfAnAccountFreeze(AccountId.Of(57)).Value, Is.EqualTo("TKO-F-57"));
        Assert.That(() => TakingOnRequestIds.OfAHold(AccountId.Of(57), 0), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void The_money_of_a_hold_is_above_zero([Values(0, -1)] int amount) => Assert.That(() => Hold(amount), Throws.InstanceOf<ArgumentOutOfRangeException>());

    [Test]
    public async Task Two_holds_are_placed_in_their_order_on_the_business_date()
    {
        await ReadyToTakeOn();

        var account = await TakenOn(Brought(await Product()) with { Holds = [Hold(120m, "Card payment"), Hold(30m, "Cheque")] });

        await using var context = Context();
        var holds = await context.Holds.AsNoTracking().OrderBy(row => row.HoldId).ToListAsync();
        Assert.That(
            holds.Select(row => (row.AccountId, row.Amount, row.Reason, row.PlacedOn, row.PlacedBy, row.PlacedAt, row.RequestId)),
            Is.EqualTo(new[]
            {
                (account.Value, NzdOf(120m), "Card payment", TheDate, "load", Clock.GetUtcNow(), $"TKO-H-{account}-1"),
                (account.Value, NzdOf(30m), "Cheque", TheDate, "load", Clock.GetUtcNow(), $"TKO-H-{account}-2"),
            }));
        var balance = (await BalanceRow(TheNumber))!;
        Assert.That((balance.Kept, balance.OnHold, balance.Available, balance.Freeze), Is.EqualTo((NzdOf(1250m), NzdOf(150m), NzdOf(1100m), (AccountFreezeInPlace?)null)));
    }

    [Test]
    public async Task Holds_of_all_that_the_account_holds_are_taken_and_of_more_the_account_is_refused()
    {
        await ReadyToTakeOn();
        var account = Brought(await Product());

        Assert.That(
            await TakeOn([account with { Holds = [Hold(1250m), Hold(0.01m)] }, account with { Balance = NzdOf(0m), Holds = [Hold(0.01m)] }]),
            Is.EqualTo(new[] { Refused(new AccountTakingOnRefusal.HoldsAboveBalance(NzdOf(1250.01m))), Refused(new AccountTakingOnRefusal.HoldsAboveBalance(NzdOf(0.01m))) }));
        Assert.That(await Counts(), Is.EqualTo((0, 0, 0, 0)));

        await TakenOn(account with { Holds = [Hold(1249.99m), Hold(0.01m)] });
        Assert.That((await BalanceRow(TheNumber))!.Available, Is.EqualTo(NzdOf(0m)));
    }

    [Test]
    public async Task What_is_looked_for_of_the_holds_stands_in_the_order_of_the_answers()
    {
        await ReadyToTakeOn(Usd);
        var account = Brought(await Product()) with { Holds = [Hold(5000m)] };
        var inUsd = new HoldToTakeOn(Money.Of(5000m, Usd), StatedReason.Of("Card payment"));

        Assert.That(
            await TakeOn([account with { Holds = [Hold(1m), inUsd], UnusedSince = TheDate }, account with { UnusedSince = TheDate }, account], transit: new Dictionary<Currency, GlAccountNumber>()),
            Is.EqualTo(new[]
            {
                Refused(new AccountTakingOnRefusal.WrongCurrency(Nzd)), Refused(new AccountTakingOnRefusal.DayAfterTheDayAsAt()),
                Refused(new AccountTakingOnRefusal.HoldsAboveBalance(NzdOf(5000m))),
            }));
    }

    [TestCase(FreezeBlocks.Debits)]
    [TestCase(FreezeBlocks.AllActivity)]
    public async Task An_account_freeze_is_in_place_and_does_not_stand_in_the_way_of_a_hold(FreezeBlocks blocks)
    {
        await ReadyToTakeOn();
        var freeze = blocks == FreezeBlocks.Debits ? OnDebits : OnAllActivity;

        var account = await TakenOn(Brought(await Product()) with { Freeze = freeze, Holds = [Hold(20m)] });

        await using var context = Context();
        var row = await context.AccountFreezes.AsNoTracking().SingleOrDefaultAsync();
        Assert.That(row, Is.Not.Null);
        Assert.That(
            (row!.AccountId, row.Blocks, row.Reason, row.PlacedOn, row.PlacedBy, row.PlacedAt, row.RequestId),
            Is.EqualTo((account.Value, blocks, freeze.Reason.Value, TheDate, "load", Clock.GetUtcNow(), $"TKO-F-{account}")));
        var balance = (await BalanceRow(TheNumber))!;
        Assert.That((balance.OnHold, balance.Freeze), Is.EqualTo((NzdOf(20m), new AccountFreezeInPlace(AccountFreezeId.Of(row.AccountFreezeId), blocks))));
    }

    [Test]
    public async Task What_was_brought_is_held_to_and_is_released_and_lifted_like_any_other()
    {
        await ReadyToTakeOn();
        var cash = await Cash();
        await TakenOn(Brought(await Product()) with { Freeze = OnDebits, Holds = [Hold(1200m)] });
        var (hold, freeze) = await Restraints();
        Assert.That(hold, Is.Not.Null);
        Assert.That(freeze, Is.Not.Null);

        await Refuses(
            Refused(new AccountPostingRefusal.AccountFrozen(TheNumber, AccountFreezeId.Of(freeze!.AccountFreezeId), FreezeBlocks.Debits)),
            reference => Debit(TheNumber, NzdOf(1m), cash, reference), TheNumber);
        await Lifted(LiftFreeze(AccountFreezeId.Of(freeze.AccountFreezeId)));
        await Refuses(Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(50m))), reference => Debit(TheNumber, NzdOf(50.01m), cash, reference), TheNumber);
        await Released(ReleaseHold(HoldId.Of(hold!.HoldId)));
        await Posted(Debit(TheNumber, NzdOf(1250m), cash));
    }

    [Test]
    public async Task The_same_account_again_is_told_so_after_its_hold_was_released_and_its_freeze_lifted()
    {
        await ReadyToTakeOn();
        var account = Brought(await Product()) with { Freeze = OnDebits, Holds = [Hold(120m), Hold(30m)] };
        var id = await TakenOn(account);
        var (hold, freeze) = await Restraints();
        Assert.That(hold, Is.Not.Null);
        await Released(ReleaseHold(HoldId.Of(hold!.HoldId)));
        await Lifted(LiftFreeze(AccountFreezeId.Of(freeze!.AccountFreezeId)));
        await Placed(PlaceHold(TheNumber, NzdOf(5m)));

        Assert.That(await TakeOn([account]), Is.EqualTo(new[] { new AccountTakingOnAnswer.AlreadyTakenOn(id) }));
    }

    [Test]
    public async Task An_account_number_that_an_account_has_with_other_holds_or_another_freeze_is_refused()
    {
        await ReadyToTakeOn();
        var (one, two) = (Hold(120m, "Card payment"), Hold(30m, "Cheque"));
        var account = Brought(await Product()) with { Freeze = OnDebits, Holds = [one, two] };
        await TakenOn(account);

        foreach (var (what, another) in new[]
        {
            ("a hold more", account with { Holds = [one, two, Hold(1m)] }),
            ("a hold less", account with { Holds = [one] }),
            ("another amount", account with { Holds = [one, Hold(30.01m, "Cheque")] }),
            ("another stated reason", account with { Holds = [one, Hold(30m, "cheque")] }),
            ("another order", account with { Holds = [two, one] }),
            ("no freeze", account with { Freeze = null }),
            ("a freeze that blocks something else", account with { Freeze = OnDebits with { Blocks = FreezeBlocks.AllActivity } }),
            ("a freeze for another stated reason", account with { Freeze = OnDebits with { Reason = OnAllActivity.Reason } }),
        })
        {
            Assert.That(await TakeOn([another]), Is.EqualTo(new[] { Refused(new AccountTakingOnRefusal.AccountNumberUsed()) }), what);
        }
    }

    private static HoldToTakeOn Hold(decimal amount, string reason = "Card payment") => new(NzdOf(amount), StatedReason.Of(reason));

    /// <summary>The first hold and the account freeze of the test's database, or null for each that there is none of.</summary>
    private async Task<(HoldRecord? Hold, AccountFreezeRecord? Freeze)> Restraints()
    {
        await using var context = Context();
        return (await context.Holds.AsNoTracking().OrderBy(row => row.HoldId).FirstOrDefaultAsync(), await context.AccountFreezes.AsNoTracking().SingleOrDefaultAsync());
    }
}
