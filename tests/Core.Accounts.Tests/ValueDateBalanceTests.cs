using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL4 R12: the balance of an account on a value date.</summary>
public sealed class ValueDateBalanceTests : AccountPostingFixture
{
    private static ValueDateBalanceAnswer Found(AccountNumber account, int valueDay, decimal credits, decimal debits, decimal balance, int? closed = null) =>
        new ValueDateBalanceAnswer.Found(account, Day(valueDay), closed is { } day ? Day(day) : null, NzdOf(credits), NzdOf(debits), NzdOf(balance));

    /// <summary>
    /// An account is opened on day 1 and credited with 100.00; on day 3 it is debited with 30.00; on day 4 it is credited with 50.00, with the
    /// value date of day 2.
    /// </summary>
    private async Task<(GlAccountNumber Cash, AccountNumber Account, Posting BackDated)> TheStory()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        await Posted(Credit(account, NzdOf(100m), cash));
        await OnDay(3);
        await Posted(Debit(account, NzdOf(30m), cash));
        await OnDay(4);
        return (cash, account, await Posted(Credit(account, NzdOf(50m), cash, valueDate: Day(2))));
    }

    [Test]
    public async Task As_the_books_stand_a_back_dated_posting_counts_from_its_value_date()
    {
        var (_, account, _) = await TheStory();

        Assert.That(await AnswerOn(Day(1), account), Is.EqualTo(Found(account, 1, 100m, 0m, 100m)));
        Assert.That(await AnswerOn(Day(2), account), Is.EqualTo(Found(account, 2, 150m, 0m, 150m)));
        Assert.That(await AnswerOn(Day(3), account), Is.EqualTo(Found(account, 3, 150m, 30m, 120m)));
        Assert.That(await AnswerOn(Day(4), account), Is.EqualTo(Found(account, 4, 150m, 30m, 120m)));
        Assert.That((await ReadAccount(account))?.Balance.Kept, Is.EqualTo(NzdOf(120m)), "on the business date it is the kept balance");
    }

    [Test]
    public async Task At_a_close_it_is_what_the_books_said_then_and_names_the_business_date()
    {
        var (_, account, _) = await TheStory();

        Assert.That(await AnswerOn(Day(1), account, Day(3)), Is.EqualTo(Found(account, 1, 100m, 0m, 100m, closed: 3)));
        Assert.That(await AnswerOn(Day(2), account, Day(3)), Is.EqualTo(Found(account, 2, 100m, 0m, 100m, closed: 3)));
        Assert.That(await AnswerOn(Day(3), account, Day(3)), Is.EqualTo(Found(account, 3, 100m, 30m, 70m, closed: 3)));
        Assert.That(await AnswerOn(Day(2), account, Day(2)), Is.EqualTo(Found(account, 2, 100m, 0m, 100m, closed: 2)));

        await OnDay(5);
        Assert.That(await BalancesOn(account, [2, 3, 4], closed: 4), Is.EqualTo(new[] { 150m, 120m, 120m }));
    }

    [Test]
    public async Task At_a_close_it_never_changes()
    {
        var (cash, account, backDated) = await TheStory();
        var before = await BalancesOn(account, [1, 2, 3], closed: 3);
        await OnDay(5);
        await Posted(Reverse(backDated.Id));
        await Posted(Debit(account, NzdOf(10m), cash, valueDate: Day(1)));

        Assert.That(before, Is.EqualTo(new[] { 100m, 100m, 70m }));
        Assert.That(await BalancesOn(account, [1, 2, 3], closed: 3), Is.EqualTo(before));
        Assert.That(await BalancesOn(account, [1]), Is.EqualTo(new[] { 90m }));
    }

    [Test]
    public async Task Before_the_opening_date_there_is_none_and_from_it_on_there_is()
    {
        await InFastForward();
        await OnDay(2);
        var account = await NewAccount();
        await OnDay(4);

        Assert.That(await AnswerOn(Day(1), account), Is.EqualTo(new ValueDateBalanceAnswer.BeforeOpening(Day(2))));
        foreach (var day in new[] { 2, 3, 4 })
        {
            Assert.That(await AnswerOn(Day(day), account), Is.EqualTo(Found(account, day, 0m, 0m, 0m)));
        }

        Assert.That(await AnswerOn(Day(1), account, Day(1)), Is.EqualTo(new ValueDateBalanceAnswer.BeforeOpening(Day(2))));
        Assert.That(await AnswerOn(Day(2), account, Day(1)), Is.EqualTo(new ValueDateBalanceAnswer.AfterBusinessDate(Day(1))));
    }

    [Test]
    public async Task There_is_none_after_the_business_date_nor_at_a_close_that_has_not_been()
    {
        var (_, account, _) = await TheStory();

        Assert.That(await AnswerOn(Day(5), account), Is.EqualTo(new ValueDateBalanceAnswer.AfterBusinessDate(Day(4))));
        Assert.That(await AnswerOn(Day(3), account, Day(2)), Is.EqualTo(new ValueDateBalanceAnswer.AfterBusinessDate(Day(2))));
        Assert.That(await AnswerOn(Day(4), account, Day(4)), Is.EqualTo(new ValueDateBalanceAnswer.NotClosed(Day(4))));
        Assert.That(await AnswerOn(Day(1), account, Day(9)), Is.EqualTo(new ValueDateBalanceAnswer.UnknownBusinessDate()));
        Assert.That(await AnswerOn(Day(1), account, Day(0)), Is.EqualTo(new ValueDateBalanceAnswer.UnknownBusinessDate()));
    }

    [Test]
    public async Task An_unknown_account_and_then_the_opening_date_are_answered_before_anything_of_the_dates()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();
        var nobodys = AccountNumber.Of($"{account.Value[..^3]}001");
        var (longAgo, never) = (Today.AddDays(-100), Today.AddDays(100));

        Assert.That(await AnswerOn(longAgo, nobodys), Is.EqualTo(new ValueDateBalanceAnswer.UnknownAccount()));
        Assert.That(await AnswerOn(never, nobodys, never), Is.EqualTo(new ValueDateBalanceAnswer.UnknownAccount()));
        Assert.That(await AnswerOn(longAgo, account, never), Is.EqualTo(new ValueDateBalanceAnswer.BeforeOpening(Today)));
    }

    [TestCase("USD", "250.00")]
    [TestCase("JPY", "100")]
    public async Task It_is_in_the_currency_of_the_account(string code, string amount)
    {
        await OnTheSharedDatabase();
        var currency = Currency.FromCode(code);
        Assert.That(Money.TryRead(amount, currency, out var money), Is.True);
        var account = await AccountWith(money!);

        Assert.That(await AnswerOn(Today, account), Is.EqualTo(new ValueDateBalanceAnswer.Found(account, Today, null, money!, Money.Zero(currency), money!)));
    }

    [Test]
    public async Task It_does_not_wait_for_a_credit_in_flight()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await AccountWith(NzdOf(100m)));
        Task<AccountPostingOutcome> credit;
        await using (var held = await HeldBalance.AfterThePosting(Database, account))
        {
            credit = Credit(account, NzdOf(1m), cash, lockTimeout: Patient);
            await held.UntilWaiting(1, credit);

            Assert.That(await Balance(TimeSpan.FromMilliseconds(200)), Is.EqualTo(NzdOf(100m)));
        }

        await Posted(credit);
        Assert.That(await Balance(null), Is.EqualTo(NzdOf(101m)));

        async Task<Money> Balance(TimeSpan? lockTimeout) =>
            ((ValueDateBalanceAnswer.Found)await ValueDateBalances(lockTimeout).AsTheBooksStand(account, Today, CancellationToken.None)).Balance;
    }

    [Test]
    public async Task It_is_read_whatever_the_state_of_the_business_date()
    {
        await InFastForward();
        var account = await AccountWith(NzdOf(100m));
        await StartAlone();

        Assert.That(await BalancesOn(account, [1]), Is.EqualTo(new[] { 100m }));
    }
}
