using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL5 R7, R8, R11, R12 and R15: what a frozen account takes, and what it does not.</summary>
public sealed class FrozenAccountTests : RestraintFixture
{
    [Test]
    public async Task An_account_that_is_frozen_for_debits_takes_money_and_gives_none()
    {
        await OnTheSharedDatabase();
        var (cash, account, another) = (await Cash(), await NewAccount(), await AccountWith(NzdOf(100m)));
        var credit = await Posted(Credit(account, NzdOf(100m), cash));
        var hold = await Placed(PlaceHold(account, NzdOf(20m)));
        var id = await Placed(PlaceFreeze(account));
        var frozen = Refused(new AccountPostingRefusal.AccountFrozen(account, id, FreezeBlocks.Debits));

        await Refuses(frozen, reference => Debit(account, NzdOf(10m), cash, reference), account);
        await Refuses(frozen, reference => Debit(account, NzdOf(1000m), cash, reference), account);
        await Refuses(frozen, reference => Transfer(account, another, NzdOf(10m), reference), account, another);
        Assert.That(await PlaceHold(account, NzdOf(10m)), Is.EqualTo(NoHold(new RestraintRefusal.AccountFrozen(account, id, FreezeBlocks.Debits))));
        Assert.That(await MoneyOf(account), Is.EqualTo((100m, 20m, 80m)));

        await Posted(Credit(account, NzdOf(50m), cash));
        await Posted(Transfer(another, account, NzdOf(10m)));
        await Posted(Reverse(credit.Id));
        await Released(ReleaseHold(hold));
        Assert.That(await MoneyOf(account), Is.EqualTo((60m, 0m, 60m)));
        Assert.That(PostingLog.Entries.Count(entry => entry.Level == LogLevel.Information && entry.Message.EndsWith(": accountFrozen.", StringComparison.Ordinal)), Is.EqualTo(3));
    }

    [Test]
    public async Task An_account_that_is_frozen_for_all_activity_takes_no_posting_but_a_reversal()
    {
        await OnTheSharedDatabase();
        var (cash, account, another) = (await Cash(), await NewAccount(), await AccountWith(NzdOf(100m)));
        var credit = await Posted(Credit(account, NzdOf(100m), cash));
        var hold = await Placed(PlaceHold(account, NzdOf(20m)));
        var id = await Placed(PlaceFreeze(account, FreezeBlocks.AllActivity));
        var frozen = Refused(new AccountPostingRefusal.AccountFrozen(account, id, FreezeBlocks.AllActivity));

        await Refuses(frozen, reference => Credit(account, NzdOf(10m), cash, reference), account);
        await Refuses(frozen, reference => Debit(account, NzdOf(10m), cash, reference), account);
        await Refuses(frozen, reference => Transfer(account, another, NzdOf(10m), reference), account, another);
        await Refuses(frozen, reference => Transfer(another, account, NzdOf(10m), reference), account, another);
        Assert.That(await PlaceHold(account, NzdOf(10m)), Is.EqualTo(NoHold(new RestraintRefusal.AccountFrozen(account, id, FreezeBlocks.AllActivity))));

        await Posted(Reverse(credit.Id));
        await Released(ReleaseHold(hold));
        Assert.That(await MoneyOf(account), Is.EqualTo((0m, 0m, 0m)));
    }

    [Test]
    public async Task A_debit_that_was_refused_goes_through_once_the_freeze_is_lifted()
    {
        await OnTheSharedDatabase();
        var (cash, account, reference) = (await Cash(), await AccountWith(NzdOf(100m)), NewReference());
        var id = await Placed(PlaceFreeze(account));
        Assert.That(await Debit(account, NzdOf(10m), cash, reference), Is.EqualTo(Refused(new AccountPostingRefusal.AccountFrozen(account, id, FreezeBlocks.Debits))));

        await Lifted(LiftFreeze(id));

        await Posted(Debit(account, NzdOf(10m), cash, reference));
        Assert.That(await MoneyOf(account), Is.EqualTo((90m, 0m, 90m)));
    }

    [Test]
    public async Task A_posting_that_was_made_before_the_freeze_is_told_so_again()
    {
        await OnTheSharedDatabase();
        var (cash, account, reference) = (await Cash(), await AccountWith(NzdOf(100m)), NewReference());
        var debit = await Posted(Debit(account, NzdOf(10m), cash, reference));
        await Placed(PlaceFreeze(account, FreezeBlocks.AllActivity));

        Assert.That(await Debit(account, NzdOf(10m), cash, reference), Is.EqualTo(Again(debit)));
    }

    [Test]
    public async Task The_currency_is_looked_at_before_the_freeze()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(100m));
        await Placed(PlaceFreeze(account));

        await Refuses(
            Refused(new AccountPostingRefusal.WrongCurrency(account, Nzd)), async reference => await Debit(account, Money.Of(1m, Usd), await Cash(Usd), reference), account);
        Assert.That(await PlaceHold(account, Money.Of(1m, Usd)), Is.EqualTo(NoHold(new RestraintRefusal.WrongCurrency(account, Nzd))));
    }

    [Test]
    public async Task An_account_is_frozen_from_when_the_freeze_is_placed_and_not_by_a_value_date()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await AccountWith(NzdOf(100m)));
        await OnDay(2);
        var id = await Placed(PlaceFreeze(account));
        await OnDay(3);
        await Refuses(
            Refused(new AccountPostingRefusal.AccountFrozen(account, id, FreezeBlocks.Debits)), reference => Debit(account, NzdOf(10m), cash, reference, valueDate: Day(1)), account);
        await Lifted(LiftFreeze(id));
        await OnDay(4);

        await Posted(Debit(account, NzdOf(10m), cash, valueDate: Day(2)));

        Assert.That(await MoneyOf(account), Is.EqualTo((90m, 0m, 90m)));
    }
}
