using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R25, with R31 and R32 for it: an interest payment that an operator asks for.</summary>
public sealed class PayingOffCycleTests : InterestFixture
{
    [Test]
    public async Task It_pays_what_has_accrued_up_to_the_last_close()
    {
        await Start();
        var account = await AccountThatHolds(1940.71m);
        await CloseUpTo(Day(10));

        var paid = (PayOffCycleOutcome.Paid)await PayOffCycle(account);

        var row = (await PaymentsOf(account)).Single();
        Assert.That(
            (paid.Payment.Date, paid.Payment.AccruedInterest, paid.Payment.Amount, paid.Payment.OffCycle, paid.Payment.PaidBy, paid.Payment.PaidAt),
            Is.EqualTo((Day(10), Unrounded(1.746639m), NzdOf(1.75m), true, "ana", Clock.GetUtcNow())));
        Assert.That(paid.Payment, Is.EqualTo(InterestPayment.Of(row, (await WithholdingsOf(account)).SingleOrDefault())));
        var posting = (await PostingsOf(PostingKind.Interest)).Single();
        Assert.That(
            (posting.Id, posting.Reference.Value, posting.BookingDate, posting.ValueDate, posting.AskedBy, posting.Narrative),
            Is.EqualTo((paid.Payment.Posting, $"INT-PAY-2026-11-10-{await IdOf(account)}", Day(10), Day(10), "ana", (Narrative?)null)));
        Assert.That((await Kept(account), await AccruedOf(account)), Is.EqualTo((1942.46m, "0.00000000")));
        Assert.That(await BalanceOf(Pair.Payable), Is.Zero);
    }

    [Test]
    public async Task Asked_again_on_that_date_it_has_paid_already_also_while_the_date_is_closing_and_on_a_later_date_it_pays_what_has_accrued_since()
    {
        await Start();
        var account = await AccountThatHolds(1940.71m);
        await CloseUpTo(Day(10));
        var paid = ((PayOffCycleOutcome.Paid)await PayOffCycle(account)).Payment;

        Assert.That(await PayOffCycle(account), Is.EqualTo(new PayOffCycleOutcome.AlreadyPaid(paid)));
        await StartTheClose(Day(10));
        Assert.That(await PayOffCycle(account), Is.EqualTo(new PayOffCycleOutcome.AlreadyPaid(paid)));
        Assert.That(await Kept(account), Is.EqualTo(1942.46m));

        await CloseUpTo(Day(11));
        Assert.That(await PayOffCycle(account), Is.InstanceOf<PayOffCycleOutcome.Paid>());
        Assert.That(await PaidTo(account), Is.EqualTo(new[] { (Day(10), "1.74663900", 1.75m), (Day(11), "0.19424600", 0.19m) }));
    }

    [Test]
    public async Task There_is_nothing_to_pay_where_nothing_that_rounds_above_zero_has_accrued()
    {
        await Start();
        var (small, ofCl, none) = (await AccountThatHolds(5m), await AccountOfCl(), await AccountThatHolds(1000m, await ProductThatPaysNone()));
        await CloseUpTo(Day(2));
        var late = await AccountThatHolds(1000m);

        foreach (var account in new[] { small, ofCl, none, late })
        {
            Assert.That(await PayOffCycle(account), Is.EqualTo(new PayOffCycleOutcome.NothingToPay()));
            Assert.That(await PaymentsOf(account), Is.Empty);
        }

        Assert.That(await AccruedOf(small), Is.EqualTo("0.00050000"));
        Assert.That(await PostingsOf(PostingKind.Interest), Is.Empty);
    }

    [Test]
    public async Task An_account_that_is_not_there_and_one_that_is_closed_are_not_paid()
    {
        await Start();
        var closed = await AccountThatHolds(0m);
        await ChangeState(closed, AccountState.Closed);

        Assert.That(await PayOffCycle(AccountNumber.Of("99-0001-0999999-000")), Is.EqualTo(new PayOffCycleOutcome.UnknownAccount()));
        Assert.That(await PayOffCycle(closed), Is.EqualTo(new PayOffCycleOutcome.AccountClosed()));
    }

    /// <summary>The reversal takes back all that had accrued, and the credit adds two days of 0.05 each. Neither is known before the close.</summary>
    [Test]
    public async Task On_the_day_of_a_back_dated_posting_an_account_is_not_paid_and_on_the_next_it_is()
    {
        await Start();
        var (reversed, credited, another) = (await AccountThatHolds(0m), await AccountThatHolds(1000m), await AccountThatHolds(1000m));
        var credit = await Credit(reversed, 1000m);
        await CloseUpTo(Day(3));
        await Reverse(credit);
        await Credit(credited, 500m, valueDate: First);

        foreach (var account in new[] { reversed, credited })
        {
            Assert.That(await PayOffCycle(account), Is.EqualTo(new PayOffCycleOutcome.BackDatedToday(Day(3))));
            Assert.That((await PaymentsOf(account), await AccruedOf(account)), Is.EqualTo((Array.Empty<object>(), "0.20000000")));
        }

        Assert.That(await PayOffCycle(another), Is.InstanceOf<PayOffCycleOutcome.Paid>(), "nothing was booked back to it");
        await CloseUpTo(Day(4));

        Assert.That(await PayOffCycle(reversed), Is.EqualTo(new PayOffCycleOutcome.NothingToPay()));
        Assert.That(await PayOffCycle(credited), Is.InstanceOf<PayOffCycleOutcome.Paid>());
        Assert.That(await PaidTo(credited), Is.EqualTo(new[] { (Day(4), "0.45000000", 0.45m) }));
    }

    [Test]
    public async Task What_was_paid_before_a_back_dated_posting_is_still_answered_and_so_is_that_there_is_nothing_to_pay()
    {
        await Start();
        var (account, none) = (await AccountThatHolds(1000m), await AccountThatHolds(0m));
        await CloseUpTo(Day(2));
        var paid = ((PayOffCycleOutcome.Paid)await PayOffCycle(account)).Payment;
        await Credit(account, 500m, valueDate: First);
        await Credit(none, 500m, valueDate: First);

        Assert.That(await PayOffCycle(account), Is.EqualTo(new PayOffCycleOutcome.AlreadyPaid(paid)));
        Assert.That(await PayOffCycle(none), Is.EqualTo(new PayOffCycleOutcome.NothingToPay()));
    }

    [Test]
    public async Task While_the_date_is_closing_and_while_a_lock_is_held_it_is_told_to_try_again_later()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(2));
        await using (await HeldBalance.AsAPosting(Database, account))
        {
            Assert.That(await PayOffCycle(account, Brief), Is.EqualTo(new PayOffCycleOutcome.TryAgainLater()));
        }

        await StartTheClose(Day(2));

        Assert.That(await PayOffCycle(account), Is.EqualTo(new PayOffCycleOutcome.TryAgainLater()));
        Assert.That(await PaymentsOf(account), Is.Empty);
    }

    [Test]
    public async Task An_account_that_is_frozen_and_one_that_is_dormant_are_paid()
    {
        await Start();
        var (frozen, dormant) = (await AccountThatHolds(1000m), await AccountThatHolds(1000m));
        await Freeze(frozen);
        await ChangeState(dormant, AccountState.Dormant);
        await CloseUpTo(Day(2));

        foreach (var account in new[] { frozen, dormant })
        {
            Assert.That(await PayOffCycle(account), Is.InstanceOf<PayOffCycleOutcome.Paid>());
            Assert.That(await Kept(account), Is.EqualTo(1000.10m));
        }
    }

    /// <summary>Both have read that the account is not paid, and wait for the lock on it, when the test lets them go on.</summary>
    [Test]
    public async Task Of_two_at_once_one_pays_and_the_other_finds_it_paid()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(2));
        Task<PayOffCycleOutcome>[] both;
        await using (var held = await HeldBalance.AsAPosting(Database, account))
        {
            both = [PayOffCycle(account), PayOffCycle(account)];
            await held.UntilWaiting(2, both);
        }

        var outcomes = await Task.WhenAll(both);

        var paid = outcomes.OfType<PayOffCycleOutcome.Paid>().Single().Payment;
        Assert.That(outcomes, Has.One.EqualTo(new PayOffCycleOutcome.AlreadyPaid(paid)));
        Assert.That(await Kept(account), Is.EqualTo(1000.10m));
        Assert.That(await PaymentsOf(account), Has.Count.EqualTo(1));
    }

    /// <summary>R23: the interest is due on 2026-12-01, and an operator had the account paid on that date before its close.</summary>
    [Test]
    public async Task The_close_of_that_date_passes_the_account_over()
    {
        await Start(Day(30));
        var (account, another) = (await AccountThatHolds(1000m), await AccountThatHolds(1000m));
        await CloseUpTo(Day(31));
        Assert.That(await PayOffCycle(account), Is.InstanceOf<PayOffCycleOutcome.Paid>());
        await StartTheClose(Day(31));

        Assert.That(await Pay(Day(31)), Is.EqualTo(new PayOutcome.Paid(1)), "the interest payments on the cycle");

        Assert.That((await PaymentsOf(account)).Single().OffCycle, Is.True);
        Assert.That((await PaymentsOf(another)).Single().OffCycle, Is.False);
    }

    [Test]
    public async Task What_is_logged_and_counted()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(2));

        var paid = ((PayOffCycleOutcome.Paid)await PayOffCycle(account)).Payment;
        await PayOffCycle(account);

        Assert.That(
            OffCycleLog.Entries.Select(entry => (entry.Level, entry.Message)),
            Is.EqualTo(new[] { (LogLevel.Information, $"Paid the interest of the account {account}, off the cycle, by the interest payment {paid.Id}, which ana asked for.") }));
        Assert.That(Meter.Of(InterestMeter.Payments), Is.EqualTo(new[] { (1L, "offCycle") }));
    }
}
