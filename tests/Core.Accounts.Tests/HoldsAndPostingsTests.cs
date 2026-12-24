using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Postings;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL5 R5, R7, R8 and R19: a posting to an account that has something on hold.</summary>
public sealed class HoldsAndPostingsTests : RestraintFixture
{
    private static AccountPostingOutcome TooMuch(decimal available) => Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(available)));

    [Test]
    public async Task A_debit_takes_what_is_available_and_no_more()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await AccountWithHold(500m, 120m));

        await Refuses(TooMuch(380m), reference => Debit(account, NzdOf(380.01m), cash, reference), account);
        await Posted(Debit(account, NzdOf(380m), cash));

        Assert.That(await MoneyOf(account), Is.EqualTo((120m, 120m, 0m)));
    }

    [Test]
    public async Task A_transfer_takes_what_is_available_and_may_go_to_an_account_with_a_hold()
    {
        await OnTheSharedDatabase();
        var (from, to) = (await AccountWithHold(500m, 120m), await AccountWithHold(50m, 50m));

        await Refuses(TooMuch(380m), reference => Transfer(from, to, NzdOf(380.01m), reference), from, to);
        await Posted(Transfer(from, to, NzdOf(380m)));

        Assert.That((await MoneyOf(from), await MoneyOf(to)), Is.EqualTo(((120m, 120m, 0m), (430m, 50m, 380m))));
    }

    [Test]
    public async Task A_credit_is_never_checked_and_moves_nothing_that_is_on_hold()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await AccountWithHold(100m, 100m));

        var credit = await Posted(Credit(account, NzdOf(50m), cash));

        Assert.That(await MoneyOf(account), Is.EqualTo((150m, 100m, 50m)));
        Assert.That(credit.Lines[1].LineNumber?.Value, Is.EqualTo(2), "the hold took no line number");
    }

    [Test]
    public async Task A_reversal_may_leave_less_than_what_is_on_hold()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        var credit = await Posted(Credit(account, NzdOf(100m), cash));
        await Placed(PlaceHold(account, NzdOf(100m)));

        await Posted(Reverse(credit.Id));

        Assert.That(await MoneyOf(account), Is.EqualTo((0m, 100m, -100m)));
        await Refuses(TooMuch(-100m), reference => Debit(account, NzdOf(0.01m), cash, reference), account);
    }

    [Test]
    public async Task A_back_dated_debit_is_held_against_what_is_available_now_and_a_hold_is_in_no_balance()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        await Posted(Credit(account, NzdOf(100m), cash));
        await OnDay(3);
        await Placed(PlaceHold(account, NzdOf(60m)));
        await OnDay(4);

        Assert.That(await BalancesOn(account, [3]), Is.EqualTo(new[] { 100m }));
        var lines = (await new AccountLinesReading(Transactions(), new AccountLines()).Read(account, 0, CancellationToken.None))!;
        Assert.That((lines.Lines.Count, lines.Balance.Kept, lines.Balance.Available), Is.EqualTo((1, NzdOf(100m), NzdOf(40m))));

        await Refuses(TooMuch(40m), reference => Debit(account, NzdOf(50m), cash, reference, valueDate: Day(2)), account);
        await Posted(Debit(account, NzdOf(40m), cash, valueDate: Day(2)));

        Assert.That(await MoneyOf(account), Is.EqualTo((60m, 60m, 0m)));
    }
}
