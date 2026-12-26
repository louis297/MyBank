using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL5 R7, R11, R14, R16 and R17: a closed account takes nothing, for good, and is still read.</summary>
public sealed class ClosedAccountTests : RestraintFixture
{
    [Test]
    public async Task A_closed_account_takes_no_posting()
    {
        await OnTheSharedDatabase();
        var (cash, another) = (await Cash(), await AccountWith(NzdOf(100m)));
        var (account, _) = await ClosedAccount(cash);
        var closed = Refused(new AccountPostingRefusal.AccountClosed(account));

        await Refuses(closed, reference => Credit(account, NzdOf(10m), cash, reference), account);
        await Refuses(closed, reference => Debit(account, NzdOf(10m), cash, reference), account);
        await Refuses(closed, reference => Transfer(account, another, NzdOf(10m), reference), account, another);
        await Refuses(closed, reference => Transfer(another, account, NzdOf(10m), reference), account, another);
        await Refuses(
            Refused(new AccountPostingRefusal.WrongCurrency(account, Nzd)), async reference => await Credit(account, Money.Of(1m, Usd), await Cash(Usd), reference), account);
    }

    [Test]
    public async Task A_closed_account_takes_no_hold_no_account_freeze_and_no_other_state()
    {
        await OnTheSharedDatabase();
        var (account, _) = await ClosedAccount(await Cash());
        var closed = new RestraintRefusal.AccountClosed(account);

        Assert.That(await PlaceHold(account, NzdOf(1m)), Is.EqualTo(NoHold(closed)));
        Assert.That(await PlaceFreeze(account), Is.EqualTo(NoFreeze(closed)));
        foreach (var state in new[] { AccountState.Open, AccountState.Dormant, AccountState.Closed })
        {
            Assert.That(await ChangeState(account, state), Is.EqualTo(NoChange(closed)));
        }

        Assert.That(((await Holds(account)).Count, (await Freezes(account)).Count, (await Changes(account)).Count), Is.EqualTo((0, 0, 1)));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(0m), 2).InState(AccountState.Closed, BusinessDateNow)));
    }

    [Test]
    public async Task What_was_written_of_a_closed_account_is_read_as_before()
    {
        await OnTheSharedDatabase();
        var (account, credit) = await ClosedAccount(await Cash());

        Assert.That((await StateOf(account), await MoneyOf(account)), Is.EqualTo(((AccountState?)AccountState.Closed, (0m, 0m, 0m))));
        var lines = (await new AccountLinesReading(Transactions(), new AccountLines()).Read(account, 0, CancellationToken.None))!;
        Assert.That(lines.Lines.Select(line => line.Amount), Is.EqualTo(new[] { NzdOf(100m), NzdOf(100m) }));
        Assert.That(lines.Lines[0].PostingId, Is.EqualTo(credit.Id));
        Assert.That(
            await AnswerOn(Today, account), Is.EqualTo(new ValueDateBalanceAnswer.Found(account, Today, null, NzdOf(100m), NzdOf(100m), NzdOf(0m))));
    }

    [Test]
    public async Task A_posting_that_was_made_before_the_closing_is_told_so_again()
    {
        await OnTheSharedDatabase();
        var cash = await Cash();
        var (account, credit) = await ClosedAccount(cash);

        Assert.That(await Credit(account, NzdOf(100m), cash, credit.Reference), Is.EqualTo(Again(credit)));
        Assert.That(await Credit(account, NzdOf(99m), cash, credit.Reference), Is.EqualTo(Used(credit)));
    }

    [Test]
    public async Task The_state_of_today_is_what_counts_and_not_that_of_a_value_date()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await AccountWith(NzdOf(100m)));
        await Posted(Debit(account, NzdOf(100m), cash));
        await OnDay(2);
        var opened = await NewAccount();
        await OnDay(3);
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(account, AccountState.Closed));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(opened, AccountState.Closed));
        await OnDay(4);

        await Refuses(
            Refused(new AccountPostingRefusal.AccountClosed(account)), reference => Credit(account, NzdOf(1m), cash, reference, valueDate: Day(2)), account);
        await Refuses(
            Refused(new AccountPostingRefusal.ValueDateBeforeOpening(opened, Day(2))), reference => Credit(opened, NzdOf(1m), cash, reference, valueDate: Day(1)), opened);
    }
}
