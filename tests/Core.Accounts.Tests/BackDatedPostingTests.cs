using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL4 R8 to R11 and R13: a credit, a debit and a transfer with a value date, and the reversal of one.</summary>
public sealed class BackDatedPostingTests : AccountPostingFixture
{
    private static AccountPostingOutcome BeforeOpening(AccountNumber account, BusinessDate openedOn) =>
        Refused(new AccountPostingRefusal.ValueDateBeforeOpening(account, openedOn));

    private static (BusinessDate, BusinessDate) Dates(Posting posting) => (posting.BookingDate, posting.ValueDate);

    [Test]
    public async Task A_credit_with_the_business_date_as_its_value_date_is_what_a_credit_with_none_is()
    {
        await OnTheSharedDatabase();
        var (cash, account, reference) = (await Cash(), await NewAccount(), NewReference());

        var posting = await Posted(Credit(account, NzdOf(500m), cash, reference, valueDate: Today));

        Assert.That(Dates(posting), Is.EqualTo((Today, Today)));
        Assert.That(await Credit(account, NzdOf(500m), cash, reference), Is.EqualTo(Again(posting)));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(500m), 1)));
    }

    [Test]
    public async Task A_value_date_outside_the_days_of_the_account_and_of_the_business_date_is_refused_and_logged()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());

        await Refuses(BeforeOpening(account, Today), reference => Credit(account, NzdOf(1m), cash, reference, valueDate: Today.AddDays(-1)), account);
        await Refuses(
            RefusedByTheLedger(new RefusalReason.ValueDateAfterBusinessDate(Today)), reference => Credit(account, NzdOf(1m), cash, reference, valueDate: Today.AddDays(1)), account);

        Assert.That(PostingLog.Entries.Select(entry => (entry.Level, entry.Message.Split(": ")[1])), Is.EqualTo(new[]
        {
            (LogLevel.Information, "valueDateBeforeOpening."), (LogLevel.Information, "valueDateAfterBusinessDate."),
        }));
        Assert.That(PostingLog.Entries.Select(entry => entry.Message), Has.All.StartsWith("Refused the credit T-"));
    }

    [Test]
    public async Task A_back_dated_credit_is_appended_moves_the_balance_at_once_and_is_logged_with_both_of_its_dates()
    {
        await InFastForward();
        var (cash, account, reference) = (await Cash(), await NewAccount(), NewReference());
        var first = await Posted(Credit(account, NzdOf(100m), cash));
        await OnDay(4);

        var second = await Posted(Credit(account, NzdOf(50m), cash, reference, "Paid in late", valueDate: Day(2)));

        Assert.That(Dates(second), Is.EqualTo((Day(4), Day(2))));
        Assert.That(second.Lines[1].LineNumber, Is.EqualTo(LineNumber.Of(2)));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(150m), 2)));
        var after = (await Postings.Read(first.Id, CancellationToken.None))!;
        Assert.That(after.Lines, Is.EqualTo(first.Lines));
        Assert.That(after with { Lines = first.Lines }, Is.EqualTo(first));
        Assert.That((PostingLog.Entries[^1].Level, PostingLog.Entries[^1].Message), Is.EqualTo(
            (LogLevel.Information, $"Posted {second.Id}, {reference}: a credit on {account}, booked on 2027-03-04 with the value date 2027-03-02, which local asked for.")));
    }

    [Test]
    public async Task A_credit_counts_from_the_opening_date_and_from_no_earlier_day()
    {
        await InFastForward();
        var cash = await Cash();
        await OnDay(2);
        var account = await NewAccount();
        await OnDay(4);

        await Refuses(BeforeOpening(account, Day(2)), reference => Credit(account, NzdOf(1m), cash, reference, valueDate: Day(1)), account);

        Assert.That(Dates(await Posted(Credit(account, NzdOf(1m), cash, valueDate: Day(2)))), Is.EqualTo((Day(4), Day(2))));
    }

    [Test]
    public async Task A_refusal_for_a_value_date_uses_nothing_up()
    {
        await InFastForward();
        var cash = await Cash();
        await OnDay(2);
        var (account, reference) = (await NewAccount(), NewReference());
        Assert.That(await Credit(account, NzdOf(1m), cash, reference, valueDate: Day(1)), Is.EqualTo(BeforeOpening(account, Day(2))));

        var posting = await Posted(Credit(account, NzdOf(1m), cash, reference, valueDate: Day(2)));

        Assert.That(posting.Lines[1].LineNumber, Is.EqualTo(LineNumber.Of(1)));
    }

    [Test]
    public async Task A_debit_counts_from_no_day_before_the_account_was_opened()
    {
        await InFastForward();
        var cash = await Cash();
        await OnDay(2);
        var account = await AccountWith(NzdOf(100m), from: cash);
        await OnDay(4);

        await Refuses(BeforeOpening(account, Day(2)), reference => Debit(account, NzdOf(30m), cash, reference, valueDate: Day(1)), account);

        Assert.That(Dates(await Posted(Debit(account, NzdOf(30m), cash, valueDate: Day(3)))), Is.EqualTo((Day(4), Day(3))));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(70m), 2)));
    }

    [Test]
    public async Task A_transfer_has_one_value_date_which_is_before_the_opening_of_neither_account()
    {
        await InFastForward();
        var first = await AccountWith(NzdOf(100m));
        await OnDay(3);
        var (second, third) = (await NewAccount(), await AccountWith(NzdOf(100m)));
        await OnDay(4);

        await Refuses(BeforeOpening(second, Day(3)), reference => Transfer(first, second, NzdOf(40m), reference, valueDate: Day(2)), first, second);
        await Refuses(BeforeOpening(third, Day(3)), reference => Transfer(third, second, NzdOf(40m), reference, valueDate: Day(2)), third, second);

        var posting = await Posted(Transfer(first, second, NzdOf(40m), valueDate: Day(3)));
        Assert.That(Dates(posting), Is.EqualTo((Day(4), Day(3))));
        Assert.That(posting.Lines, Has.Count.EqualTo(2));
        Assert.That((await BalanceRow(first), await BalanceRow(second)), Is.EqualTo((Holds(NzdOf(60m), 2), Holds(NzdOf(40m), 1))));
    }

    [Test]
    public async Task The_reason_about_the_opening_date_comes_after_the_currency_and_before_the_money_and_the_ledgers_reasons()
    {
        await OnTheSharedDatabase();
        var (cash, inUsd, account) = (await Cash(), await Cash(Usd), await AccountWith(NzdOf(100m)));
        var nobodys = AccountNumber.Of($"{account.Value[..^3]}001");
        var (before, after) = (Today.AddDays(-1), Today.AddDays(1));

        await Refuses(Refused(new AccountPostingRefusal.WrongCurrency(account, Nzd)), reference => Credit(account, Money.Of(1m, Usd), inUsd, reference, valueDate: before), account);
        await Refuses(BeforeOpening(account, Today), reference => Debit(account, NzdOf(100.01m), cash, reference, valueDate: before), account);
        await Refuses(Refused(new AccountPostingRefusal.UnknownAccount(nobodys)), reference => Credit(nobodys, NzdOf(1m), cash, reference, valueDate: before), account);
        await Refuses(Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(100m))), reference => Debit(account, NzdOf(100.01m), cash, reference, valueDate: after), account);
        await Refuses(RefusedByTheLedger(new RefusalReason.ValueDateAfterBusinessDate(Today)), reference => Debit(account, NzdOf(100m), cash, reference, valueDate: after), account);
    }

    [Test]
    public async Task A_repeat_is_told_by_its_value_date_too()
    {
        await InFastForward();
        var (cash, account, ofDayOne, backDated) = (await Cash(), await NewAccount(), NewReference(), NewReference());
        var first = await Posted(Credit(account, NzdOf(1m), cash, ofDayOne));
        await OnDay(4);
        var second = await Posted(Credit(account, NzdOf(50m), cash, backDated, valueDate: Day(2)));

        Assert.That(await Credit(account, NzdOf(50m), cash, backDated, valueDate: Day(2)), Is.EqualTo(Again(second)));
        Assert.That(await Credit(account, NzdOf(50m), cash, backDated), Is.EqualTo(Used(second)));
        Assert.That(await Credit(account, NzdOf(50m), cash, backDated, valueDate: Day(3)), Is.EqualTo(Used(second)));
        Assert.That(await Credit(account, NzdOf(1m), cash, ofDayOne), Is.EqualTo(Again(first)));

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(51m), 2)));
    }

    [Test]
    public async Task Under_the_reference_of_a_posting_no_opening_date_is_looked_at()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        var posting = await Posted(Credit(account, NzdOf(1m), cash));

        Assert.That(await Credit(account, NzdOf(1m), cash, posting.Reference, valueDate: Today.AddDays(-1)), Is.EqualTo(Used(posting)));
    }

    [Test]
    public async Task A_credit_with_a_value_date_is_to_be_tried_again_later_while_the_core_takes_no_business()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        await StartAlone();

        await Refuses(new AccountPostingOutcome.TryAgainLater(), reference => Credit(account, NzdOf(1m), cash, reference, valueDate: Day(1)), account);
    }

    /// <summary>ADR 0008 point 33: nothing looks at what the account held on the value date.</summary>
    [Test]
    public async Task A_back_dated_debit_is_checked_against_what_the_account_holds_now()
    {
        await InFastForward();
        var (cash, late, spent) = (await Cash(), await NewAccount(), await AccountWith(NzdOf(100m)));
        await OnDay(2);
        await Posted(Debit(spent, NzdOf(100m), cash));
        await OnDay(3);
        await Posted(Credit(late, NzdOf(100m), cash));
        await Refuses(
            Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(0m))), reference => Debit(spent, NzdOf(50m), cash, reference, valueDate: Day(1)), spent);
        Assert.That(await BalancesOn(spent, [1]), Is.EqualTo(new[] { 100m }), "it held the money on that day");
        await OnDay(4);

        Assert.That(Dates(await Posted(Debit(late, NzdOf(80m), cash, valueDate: Day(2)))), Is.EqualTo((Day(4), Day(2))));

        Assert.That(await BalanceRow(late), Is.EqualTo(Holds(NzdOf(20m), 2)));
        Assert.That(await BalancesOn(late, [2, 3]), Is.EqualTo(new[] { -80m, 20m }));
    }

    [Test]
    public async Task A_back_dated_credit_can_be_spent_at_once()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        await OnDay(3);

        Assert.That(Dates(await Posted(Credit(account, NzdOf(100m), cash, valueDate: Day(1)))), Is.EqualTo((Day(3), Day(1))));
        await Posted(Debit(account, NzdOf(100m), cash));

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(0m), 2)));
    }

    [Test]
    public async Task A_back_dated_transfer_is_checked_against_what_the_first_account_holds_now()
    {
        await InFastForward();
        var (cash, first, second) = (await Cash(), await NewAccount(), await NewAccount());
        await OnDay(3);
        await Posted(Credit(first, NzdOf(100m), cash));
        await OnDay(4);

        await Refuses(
            Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(100m))), reference => Transfer(first, second, NzdOf(120m), reference, valueDate: Day(2)), first, second);

        Assert.That(Dates(await Posted(Transfer(first, second, NzdOf(80m), valueDate: Day(2)))), Is.EqualTo((Day(4), Day(2))));
        Assert.That((await BalancesOn(first, [2]), await BalancesOn(second, [2])), Is.EqualTo((new[] { -80m }, new[] { 80m })));
    }

    [Test]
    public async Task The_reversal_of_a_back_dated_credit_counts_from_the_same_past_day_and_is_logged_with_both_of_its_dates()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await AccountWith(NzdOf(100m)));
        await OnDay(4);
        var credit = await Posted(Credit(account, NzdOf(50m), cash, valueDate: Day(2)));
        await OnDay(5);

        var reversal = await Posted(Reverse(credit.Id));

        Assert.That(Dates(reversal), Is.EqualTo((Day(5), Day(2))));
        Assert.That(reversal.Lines[1].LineNumber, Is.EqualTo(LineNumber.Of(3)));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(100m), 3, Day(4))), "a reversal is no use of the account");
        Assert.That(await BalancesOn(account, [1, 2, 3, 4, 5]), Is.All.EqualTo(100m));
        Assert.That((await BalancesOn(account, [2], closed: 4), await BalancesOn(account, [2], closed: 3)), Is.EqualTo((new[] { 150m }, new[] { 100m })));
        Assert.That(ReversingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (
                LogLevel.Information,
                $"Posted {reversal.Id}, {reversal.Reference}: a reversal of the posting {credit.Id} on {account}, booked on 2027-03-05 with the value date 2027-03-02, which local asked for."),
        }));
    }

    [Test]
    public async Task A_back_dated_credit_that_is_reversed_on_the_day_it_was_booked_leaves_every_balance_as_it_was()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await AccountWith(NzdOf(100m)));
        await OnDay(4);
        var before = await BalancesOn(account, [1, 2, 3, 4]);
        var credit = await Posted(Credit(account, NzdOf(50m), cash, valueDate: Day(2)));
        Assert.That(await BalancesOn(account, [1, 2, 3, 4]), Is.EqualTo(new[] { 100m, 150m, 150m, 150m }));

        var reversal = await Posted(Reverse(credit.Id));

        Assert.That((Dates(credit), Dates(reversal)), Is.EqualTo(((Day(4), Day(2)), (Day(4), Day(2)))));
        Assert.That(await BalancesOn(account, [1, 2, 3, 4]), Is.EqualTo(before));
    }

    [Test]
    public async Task An_ordinary_credit_that_is_reversed_later_is_gone_from_the_past_but_not_from_what_the_books_said_then()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        var credit = await Posted(Credit(account, NzdOf(100m), cash));
        await OnDay(2);
        await Posted(Debit(account, NzdOf(80m), cash));
        await OnDay(3);

        await Posted(Reverse(credit.Id));

        Assert.That(await BalancesOn(account, [1, 2, 3]), Is.EqualTo(new[] { 0m, -80m, -80m }), "a past balance may be below zero");
        Assert.That(await BalancesOn(account, [1, 2], closed: 2), Is.EqualTo(new[] { 100m, 20m }));
    }

    [Test]
    public async Task The_reversal_of_a_back_dated_GL_posting_counts_from_the_same_past_day()
    {
        await InFastForward();
        var (cash, capital) = (await Cash(), await Database.OpenGlAccount(GlAccountType.Equity, Nzd, clock: Clock));
        await OnDay(3);
        var posting = await GlPosting(capital, cash, NzdOf(100m), valueDate: Day(1));
        await OnDay(4);

        var reversal = await Posted(Reverse(posting.Id));

        Assert.That(Dates(reversal), Is.EqualTo((Day(4), Day(1))));
        Assert.That(await BalanceRows(), Is.Zero);
        Assert.That(ReversingLog.Entries.Single().Message, Does.EndWith("booked on 2027-03-04 with the value date 2027-03-01, which local asked for."));
    }
}
