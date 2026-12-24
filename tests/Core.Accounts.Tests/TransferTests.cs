using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL7 R9 and R12 to R15: a transfer.</summary>
public sealed class TransferTests : AccountPostingFixture
{
    [Test]
    public async Task A_transfer_is_one_posting_that_names_both_accounts()
    {
        await OnTheSharedDatabase();
        var (cash, deposits) = (await Cash(), await Deposits());
        var (first, second) = (await AccountWith(NzdOf(100m), deposits, cash), await NewAccount(deposits));

        var posting = await Posted(Transfer(first, second, NzdOf(40m), narrative: "Rent"));

        Assert.That((posting.Kind, posting.AskedBy, posting.Narrative), Is.EqualTo((PostingKind.Movement, "local", Narrative.Of("Rent"))));
        Assert.That(posting.Lines, Is.EqualTo(new[]
        {
            PostingLine.Of(deposits, Side.Debit, NzdOf(40m), await IdOf(first), LineNumber.Of(2)),
            PostingLine.Of(deposits, Side.Credit, NzdOf(40m), await IdOf(second), LineNumber.Of(1)),
        }));
        Assert.That(await BalanceRow(first), Is.EqualTo(Holds(NzdOf(60m), 2)));
        Assert.That(await BalanceRow(second), Is.EqualTo(Holds(NzdOf(40m), 1)));
        Assert.That((await BalanceOf(deposits), await BalanceOf(cash)), Is.EqualTo((NzdOf(100m), NzdOf(100m))));
        Assert.That(PostingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Posted {posting.Id}, {posting.Reference}: a transfer on {first} and {second}, booked on 2030-01-01 with the value date 2030-01-01, which local asked for."),
        }));
    }

    [Test]
    public async Task A_transfer_between_accounts_under_two_liabilities_moves_the_money_from_one_to_the_other()
    {
        await OnTheSharedDatabase();
        var (deposits, savings) = (await Deposits(), await Deposits());
        var (first, second) = (await AccountWith(NzdOf(100m), deposits), await AccountWith(NzdOf(5m), savings));

        await Posted(Transfer(first, second, NzdOf(100m)));

        Assert.That((await BalanceOf(deposits), await BalanceOf(savings)), Is.EqualTo((NzdOf(0m), NzdOf(105m))));
        Assert.That(await BalanceRow(first), Is.EqualTo(Holds(NzdOf(0m), 2)), "all that it held");
        Assert.That(await BalanceRow(second), Is.EqualTo(Holds(NzdOf(105m), 2)));
    }

    [Test]
    public async Task A_transfer_that_is_refused_leaves_nothing()
    {
        await OnTheSharedDatabase();
        var (first, second, inUsd) = (await AccountWith(NzdOf(100m)), await NewAccount(), await NewAccount(currency: Usd));
        var (nobodys, another) = (AccountNumber.Of($"{first.Value[..^3]}001"), AccountNumber.Of($"{second.Value[..^3]}001"));

        await Refuses(new AccountPostingRefusal.UnknownAccount(nobodys), nobodys, second, NzdOf(1m));
        await Refuses(new AccountPostingRefusal.UnknownAccount(another), first, another, NzdOf(1m));
        await Refuses(new AccountPostingRefusal.UnknownAccount(nobodys), nobodys, another, NzdOf(1m));
        await Refuses(new AccountPostingRefusal.SameAccount(), first, first, NzdOf(1m));
        await Refuses(new AccountPostingRefusal.WrongCurrency(first, Nzd), first, second, Money.Of(1m, Usd));
        await Refuses(new AccountPostingRefusal.WrongCurrency(inUsd, Usd), first, inUsd, NzdOf(1m));
        await Refuses(new AccountPostingRefusal.InsufficientFunds(NzdOf(100m)), first, second, NzdOf(100.01m));

        Task Refuses(AccountPostingRefusal reason, AccountNumber from, AccountNumber to, Money amount) =>
            this.Refuses(Refused(reason), reference => Transfer(from, to, amount, reference), first, second, inUsd);
    }

    [Test]
    public async Task Two_transfers_in_opposite_directions_lock_the_accounts_in_one_order_and_do_not_deadlock()
    {
        await OnTheSharedDatabase();
        var (first, second) = (await AccountWith(NzdOf(100m)), await AccountWith(NzdOf(100m)));
        Assert.That((await IdOf(first)).Value, Is.LessThan((await IdOf(second)).Value));
        var clock = new CountingClock(Clock);
        var postings = AccountPostings(Patient, taking: new BusinessDateTaking(Calendar, clock));
        Task<AccountPostingOutcome> there, back;
        await using (var held = await HeldBalance.AsAPosting(Database, first))
        {
            there = postings.Transfer(NewReference(), first, second, NzdOf(10m), null, null, AskedBy.Of("local"), CancellationToken.None);
            back = postings.Transfer(NewReference(), second, first, NzdOf(25m), null, null, AskedBy.Of("local"), CancellationToken.None);
            await held.UntilWaiting(2, there, back);

            Assert.That(await HeldBalance.IsHeld(Database, second), Is.False, "neither has the lock on the second account");
        }

        await Posted(there);
        await Posted(back);
        Assert.That(clock.Reads, Is.EqualTo(2), "each took the business date once: neither was run again");
        Assert.That(await BalanceRow(first), Is.EqualTo(Holds(NzdOf(115m), 3)));
        Assert.That(await BalanceRow(second), Is.EqualTo(Holds(NzdOf(85m), 3)));
    }

    [Test]
    public async Task Transfers_between_different_accounts_do_not_wait_for_each_other()
    {
        await OnTheSharedDatabase();
        var (first, second) = (await AccountWith(NzdOf(100m)), await NewAccount());
        var (third, fourth) = (await AccountWith(NzdOf(100m)), await NewAccount());
        Task<AccountPostingOutcome> one, other;
        await using (var heldFirst = await HeldBalance.AfterThePosting(Database, first))
        await using (var heldThird = await HeldBalance.AfterThePosting(Database, third))
        {
            one = Transfer(first, second, NzdOf(1m), lockTimeout: Patient);
            other = Transfer(third, fourth, NzdOf(2m), lockTimeout: Patient);

            // Each waits for the test alone, where its posting is written and its balances are to move.
            await heldFirst.UntilWaiting(1, one);
            await heldThird.UntilWaiting(1, other);
        }

        await Posted(one);
        await Posted(other);
    }
}
