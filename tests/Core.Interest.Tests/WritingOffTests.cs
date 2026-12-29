using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.States;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Interest.WriteOffs;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE6 R18 to R20, with R25 and R26 for them: accrued interest below zero, and what an operator writes off.</summary>
public sealed class WritingOffTests : InterestFixture
{
    /// <summary>2027-01-01, the first day on which interest is due after the fourth example.</summary>
    private static readonly BusinessDate NextDue = Day(62);

    /// <summary>The 28 days to the end of December earn 0.00030000 each, on the 3.00 that the account holds.</summary>
    [Test]
    public async Task Accrued_interest_below_zero_is_carried_and_nothing_is_taken_from_the_account()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();

        await CloseUpTo(NextDue);

        Assert.That((await AccruedOf(account), await Kept(account), await BalanceOf(Pair.Payable)), Is.EqualTo(("-2.99070000", 3m, -2.99m)));
        Assert.That(await PayOffCycle(account), Is.EqualTo(new PayOffCycleOutcome.NothingToPay()));
        Assert.That(await AskFor(AccountState.Closed, account), Is.EqualTo(new StateChangeOutcome.AccruedInterest(Unrounded(-2.9907m), NzdOf(-2.99m))));

        await CloseUpTo(NextDue.AddDays(1));

        Assert.That(await PaidTo(account), Is.EqualTo(new[] { (Day(31), "3.00000000", 3m) }));
        Assert.That(await Kept(account), Is.EqualTo(3m));
    }

    [Test]
    public async Task The_accruals_that_follow_raise_it_and_the_next_payment_pays_what_is_left()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        await Credit(account, 10000m);

        await CloseUpTo(NextDue.AddDays(1));

        Assert.That((await PaidTo(account))[^1], Is.EqualTo((NextDue, "25.00930000", 25.01m)));
    }

    [Test]
    public async Task It_gives_up_what_the_account_has_accrued_below_zero()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        var expense = await BalanceOf(Pair.Expense);

        var writtenOff = (WriteOffOutcome.WrittenOff)await WriteOff(account, "Booked in error");

        var row = (await WriteOffsOf(account)).Single();
        var its = writtenOff.WriteOff;
        Assert.That(
            (its.Date, its.AccruedInterest, its.Amount, its.Reason.Value, its.WrittenOffBy, its.WrittenOffAt),
            Is.EqualTo((Day(34), Unrounded(-2.9991m), NzdOf(3m), "Booked in error", "ana", Clock.GetUtcNow())));
        Assert.That(its, Is.EqualTo(InterestWriteOff.Of(row)));
        var posting = (await PostingsOf(PostingKind.Accrual))[^1];
        Assert.That(
            (posting.Id, posting.Reference.Value, posting.BookingDate, posting.ValueDate, posting.AskedBy, posting.Narrative),
            Is.EqualTo((its.Posting, $"INT-WOF-2026-12-04-{await IdOf(account)}", Day(34), Day(34), "ana", (Narrative?)null)));
        Assert.That(posting.Lines, Is.EqualTo(new[] { PostingLine.Of(Pair.Expense, Side.Debit, NzdOf(3m)), PostingLine.Of(Pair.Payable, Side.Credit, NzdOf(3m)) }));
        Assert.That((await AccruedOf(account), await Kept(account)), Is.EqualTo(("0.00000000", 3m)));
        Assert.That((await BalanceOf(Pair.Payable), await BalanceOf(Pair.Expense)), Is.EqualTo((0m, expense + 3m)));
        Assert.That((await Compare()).Agrees, Is.True);
    }

    [Test]
    public async Task Asked_again_on_that_date_it_has_written_off_already_also_while_the_date_is_closing()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        var writeOff = ((WriteOffOutcome.WrittenOff)await WriteOff(account)).WriteOff;

        Assert.That(await WriteOff(account, "Another reason"), Is.EqualTo(new WriteOffOutcome.AlreadyWrittenOff(writeOff)));
        await StartTheClose(Day(34));
        Assert.That(await WriteOff(account), Is.EqualTo(new WriteOffOutcome.AlreadyWrittenOff(writeOff)));

        Assert.That(await WriteOffsOf(account), Has.Count.EqualTo(1));
        Assert.That(await BalanceOf(Pair.Payable), Is.Zero);
    }

    [Test]
    public async Task The_account_can_then_be_emptied_and_closed()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        await WriteOff(account);
        await Debit(account, 3m);

        Assert.That(await AskFor(AccountState.Closed, account), Is.InstanceOf<StateChangeOutcome.Answered>());

        Assert.That(await StateOf(account), Is.EqualTo(AccountState.Closed));
    }

    /// <summary>What the account earns from the date of the write-off on is paid, and the 2.99910000 below zero is not in it. The close of that date accrues for it.</summary>
    [Test]
    public async Task The_accrued_interest_starts_again_at_a_write_off()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        await WriteOff(account);

        await CloseUpTo(NextDue);
        Assert.That((await Compare()).Agrees, Is.True);
        await CloseUpTo(NextDue.AddDays(1));

        Assert.That((await PaidTo(account))[^1], Is.EqualTo((NextDue, "0.00840000", 0.01m)));
    }

    /// <summary>Two credits of 1,000.00 earned interest that was paid. The reversal of each takes the accrued interest below zero.</summary>
    [Test]
    public async Task An_account_that_goes_below_zero_again_is_written_off_again_on_a_later_date()
    {
        await Start();
        var account = await AccountThatHolds(0m);
        var (one, two) = (await Credit(account, 1000m), await Credit(account, 1000m));
        await CloseUpTo(Day(33));
        await Reverse(one);
        await CloseUpTo(Day(34));
        Assert.That(await WriteOff(account, expected: NzdOf(2.70m)), Is.InstanceOf<WriteOffOutcome.WrittenOff>());
        await Reverse(two);
        await CloseUpTo(Day(35));

        Assert.That(await WriteOff(account, expected: NzdOf(3.30m)), Is.InstanceOf<WriteOffOutcome.WrittenOff>());

        Assert.That(
            (await WriteOffsOf(account)).Select(row => (row.BusinessDate, row.AccruedInterest.ToString(), row.Amount.Amount)),
            Is.EqualTo(new[] { (Day(34), "-2.69820000", 2.70m), (Day(35), "-3.29940000", 3.30m) }));
        Assert.That((await Compare()).Agrees, Is.True);
    }

    [TestCase(2.99, "NZD")]
    [TestCase(3.01, "NZD")]
    [TestCase(3.00, "USD")]
    public async Task Another_amount_than_the_expected_one_is_not_written_off(decimal expected, string currency)
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();

        Assert.That(
            await WriteOff(account, expected: Money.Of(expected, Currency.FromCode(currency))),
            Is.EqualTo(new WriteOffOutcome.NotTheExpectedAmount(Unrounded(-2.9991m), NzdOf(3m))));

        Assert.That((await WriteOffsOf(account), await AccruedOf(account)), Is.EqualTo((Array.Empty<object>(), "-2.99910000")));
        Assert.That(await BalanceOf(Pair.Payable), Is.EqualTo(-3m));
    }

    /// <summary>The answer to the first request was lost, and the account has gone below zero again by the time that it is sent again.</summary>
    [Test]
    public async Task Sent_again_on_a_later_date_a_request_does_not_write_off_what_came_since()
    {
        await Start();
        var account = await AccountThatHolds(0m);
        var (one, two) = (await Credit(account, 1000m), await Credit(account, 1000m));
        await CloseUpTo(Day(33));
        await Reverse(one);
        await CloseUpTo(Day(34));
        Assert.That(await WriteOff(account, expected: NzdOf(2.70m)), Is.InstanceOf<WriteOffOutcome.WrittenOff>());
        await Reverse(two);
        await CloseUpTo(Day(35));

        Assert.That(await WriteOff(account, expected: NzdOf(2.70m)), Is.EqualTo(new WriteOffOutcome.NotTheExpectedAmount(Unrounded(-3.2994m), NzdOf(3.30m))));

        Assert.That(await WriteOffsOf(account), Has.Count.EqualTo(1));
        Assert.That(await AccruedOf(account), Is.EqualTo("-3.29940000"));
    }

    [Test]
    public async Task Sent_again_on_a_later_date_with_nothing_below_zero_it_finds_nothing_to_write_off()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        await WriteOff(account);
        await CloseUpTo(Day(35));

        Assert.That(await WriteOff(account), Is.EqualTo(new WriteOffOutcome.NothingToWriteOff()));
    }

    /// <summary>The credit that comes late gives back 0.10 for each of ten days. Until the close nothing says so.</summary>
    [Test]
    public async Task On_the_day_of_a_back_dated_posting_nothing_is_written_off_and_on_the_next_what_is_left_is()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        await Credit(account, 1000m, valueDate: Day(24));

        Assert.That(await WriteOff(account, expected: NzdOf(2.99m)), Is.EqualTo(new WriteOffOutcome.NotTheExpectedAmount(Unrounded(-2.9991m), NzdOf(3m))), "looked at first");
        Assert.That(await WriteOff(account), Is.EqualTo(new WriteOffOutcome.BackDatedToday(Day(34))));
        Assert.That((await WriteOffsOf(account), await AccruedOf(account)), Is.EqualTo((Array.Empty<object>(), "-2.99910000")));

        await CloseUpTo(Day(35));

        Assert.That(await AccruedOf(account), Is.EqualTo("-1.89880000"));
        Assert.That(await WriteOff(account, expected: NzdOf(1.90m)), Is.InstanceOf<WriteOffOutcome.WrittenOff>());
        Assert.That((await Compare()).Agrees, Is.True);
    }

    [Test]
    public async Task What_was_written_off_before_a_back_dated_posting_is_still_answered_and_so_is_that_there_is_nothing_to_write_off()
    {
        await Start();
        var none = await AccountThatHolds(0m);
        var account = await AccountThatWasPaidTooMuch();
        var writeOff = ((WriteOffOutcome.WrittenOff)await WriteOff(account)).WriteOff;
        await Credit(account, 1000m, valueDate: Day(33));
        await Credit(none, 1000m, valueDate: Day(33));

        Assert.That(await WriteOff(account), Is.EqualTo(new WriteOffOutcome.AlreadyWrittenOff(writeOff)));
        Assert.That(await WriteOff(none), Is.EqualTo(new WriteOffOutcome.NothingToWriteOff()));
    }

    [Test]
    public async Task There_is_nothing_to_write_off_where_nothing_that_rounds_below_zero_has_accrued()
    {
        await Start();
        var (above, zero, ofCl, none) = (await AccountThatHolds(1000m), await AccountThatHolds(0m), await AccountOfCl(), await AccountThatHolds(1000m, await ProductThatPaysNone()));
        await CloseUpTo(Day(2));
        var late = await AccountThatHolds(1000m);

        foreach (var account in new[] { above, zero, ofCl, none, late })
        {
            Assert.That(await WriteOff(account), Is.EqualTo(new WriteOffOutcome.NothingToWriteOff()));
        }

        WroteWrongInterest = true;
        await AsTheOwner($"UPDATE core.AccruedInterest SET Amount = -0.004 WHERE AccountId = {await IdOf(above)}");
        Assert.That(await WriteOff(above), Is.EqualTo(new WriteOffOutcome.NothingToWriteOff()));
        Assert.That((await WriteOffsOf(above), await AccruedOf(above)), Is.EqualTo((Array.Empty<object>(), "-0.00400000")));
    }

    [Test]
    public async Task An_account_that_is_not_there_and_one_that_is_closed_are_not_written_off()
    {
        await Start();
        var closed = await AccountThatHolds(0m);
        await ChangeState(closed, AccountState.Closed);

        Assert.That(await WriteOff(AccountNumber.Of("99-0001-0999999-000")), Is.EqualTo(new WriteOffOutcome.UnknownAccount()));
        Assert.That(await WriteOff(closed), Is.EqualTo(new WriteOffOutcome.AccountClosed()));
    }

    /// <summary>It posts to no account, so a posting that holds one does not hold it up.</summary>
    [Test]
    public async Task It_waits_for_no_lock_on_the_account_and_is_told_to_try_again_later_without_the_business_date()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        await using (await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive"))
        {
            Assert.That(await WriteOff(account, lockTimeout: Brief), Is.EqualTo(new WriteOffOutcome.TryAgainLater()));
        }

        await using (await HeldBalance.AsAPosting(Database, account))
        {
            Assert.That(await WriteOff(account, lockTimeout: Brief), Is.InstanceOf<WriteOffOutcome.WrittenOff>());
        }
    }

    [Test]
    public async Task While_the_date_is_closing_it_is_told_to_try_again_later()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        await StartTheClose(Day(34));

        Assert.That(await WriteOff(account), Is.EqualTo(new WriteOffOutcome.TryAgainLater()));

        Assert.That(await WriteOffsOf(account), Is.Empty);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task An_account_that_is_frozen_and_one_that_is_dormant_are_written_off(bool isFrozen)
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        await (isFrozen ? Freeze(account) : ChangeState(account, AccountState.Dormant));

        Assert.That(await WriteOff(account), Is.InstanceOf<WriteOffOutcome.WrittenOff>());
    }

    [Test]
    public async Task Of_two_at_once_one_writes_off_and_the_other_finds_it_written_off()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();

        var outcomes = await Task.WhenAll(WriteOff(account), WriteOff(account));

        var writeOff = outcomes.OfType<WriteOffOutcome.WrittenOff>().Single().WriteOff;
        Assert.That(outcomes, Has.One.EqualTo(new WriteOffOutcome.AlreadyWrittenOff(writeOff)));
        Assert.That(await WriteOffsOf(account), Has.Count.EqualTo(1));
        Assert.That(await BalanceOf(Pair.Payable), Is.Zero);
    }

    [Test]
    public async Task What_is_logged_names_no_amount_and_no_reason()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();

        var writeOff = ((WriteOffOutcome.WrittenOff)await WriteOff(account)).WriteOff;
        await WriteOff(account);

        Assert.That(
            WritingOffLog.Entries.Select(entry => (entry.Level, entry.Message)),
            Is.EqualTo(new[] { (LogLevel.Information, $"Wrote off the accrued interest of the account {account}, by the interest write-off {writeOff.Id}, which ana asked for.") }));
    }
}
