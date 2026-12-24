using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL7 R13 and R17: an account posting that is asked for again, and two at once.</summary>
public sealed class AccountPostingRepeatTests : AccountPostingFixture
{
    [Test]
    public async Task A_posting_that_is_asked_for_again_is_told_what_the_first_was_and_moves_nothing()
    {
        await OnTheSharedDatabase();
        var (cash, account, reference) = (await Cash(), await NewAccount(), NewReference());
        var posting = await Posted(Credit(account, NzdOf(500m), cash, reference, "Paid in"));

        Assert.That(await Credit(account, NzdOf(500m), cash, reference, "Paid in"), Is.EqualTo(Again(posting)));
        Assert.That(await Credit(account, NzdOf(500m), cash, reference, "Another text"), Is.EqualTo(Again(posting)));
        Assert.That(
            await AccountPostings().Credit(reference, account, NzdOf(500m), cash, null, null, AskedBy.Of("another"), CancellationToken.None),
            Is.EqualTo(Again(posting)));

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(500m), 1)));
        Assert.That(PostingLog.Entries, Has.Count.EqualTo(1), "a repeat logs nothing");
    }

    [Test]
    public async Task A_posting_that_is_asked_for_again_on_a_later_day_was_booked_on_the_first()
    {
        await InFastForward();
        var (cash, account, reference) = (await Cash(), await NewAccount(), NewReference());
        var posting = await Posted(Credit(account, NzdOf(1m), cash, reference));
        Assert.That(await Closing().Close(First, CancellationToken.None), Is.InstanceOf<CloseOutcome.Closed>());

        Assert.That(await Credit(account, NzdOf(1m), cash, reference), Is.EqualTo(new AccountPostingOutcome.AlreadyPosted(posting.Id, First, First)));
    }

    [Test]
    public async Task A_debit_that_took_all_is_already_posted_and_not_refused_for_the_money_that_it_took()
    {
        await OnTheSharedDatabase();
        var (cash, account, reference) = (await Cash(), await AccountWith(NzdOf(100m)), NewReference());
        var posting = await Posted(Debit(account, NzdOf(100m), cash, reference));

        Assert.That(await Debit(account, NzdOf(100m), cash, reference), Is.EqualTo(Again(posting)));

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(0m), 2)));
    }

    [Test]
    public async Task Other_content_under_a_reference_is_refused_whatever_else_is_wrong_with_it()
    {
        await OnTheSharedDatabase();
        var (cash, account, another, reference) = (await Cash(), await NewAccount(), await NewAccount(), NewReference());
        var nobodys = AccountNumber.Of($"{account.Value[..^3]}001");
        var posting = await Posted(Credit(account, NzdOf(500m), cash, reference));

        Assert.That(await Credit(account, NzdOf(400m), cash, reference), Is.EqualTo(Used(posting)), "another amount");
        Assert.That(await Credit(another, NzdOf(500m), cash, reference), Is.EqualTo(Used(posting)), "another account");
        Assert.That(await Credit(account, NzdOf(500m), await Cash(), reference), Is.EqualTo(Used(posting)), "another other side");
        Assert.That(await Debit(account, NzdOf(500m), cash, reference), Is.EqualTo(Used(posting)), "a debit");
        Assert.That(await Transfer(account, another, NzdOf(500m), reference), Is.EqualTo(Used(posting)), "a transfer");
        Assert.That(await Transfer(account, account, NzdOf(500m), reference), Is.EqualTo(Used(posting)), "a transfer from an account to itself");
        Assert.That(await Credit(nobodys, NzdOf(500m), cash, reference), Is.EqualTo(Used(posting)), "an account that is not there");
        Assert.That(await Credit(account, Money.Of(500m, Usd), cash, reference), Is.EqualTo(Used(posting)), "another currency");
        Assert.That(await Debit(account, NzdOf(500.01m), cash, reference), Is.EqualTo(Used(posting)), "more than the account holds");

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(500m), 1)));
        Assert.That(await BalanceRow(another), Is.EqualTo(AccountBalance.OfANewAccount(Nzd)));
        Assert.That(
            PostingLog.Entries.Skip(1).Select(entry => (entry.Level, entry.Message)),
            Is.EqualTo(new[] { "credit", "credit", "credit", "debit", "transfer", "transfer", "credit", "credit", "debit" }.Select(word =>
                (LogLevel.Warning, $"Refused the {word} {reference}: referenceUsed."))));
    }

    [Test]
    public async Task A_request_under_a_used_reference_is_answered_while_the_core_takes_no_business()
    {
        await InFastForward();
        var (cash, account, reference) = (await Cash(), await NewAccount(), NewReference());
        var posting = await Posted(Credit(account, NzdOf(500m), cash, reference));
        await StartAlone();

        Assert.That(await Credit(account, NzdOf(500m), cash, reference), Is.EqualTo(Again(posting)));
        Assert.That(await Credit(account, NzdOf(400m), cash, reference), Is.EqualTo(Used(posting)));
        Assert.That(await Credit(AccountNumber.Of($"{account.Value[..^3]}001"), NzdOf(500m), cash, reference), Is.EqualTo(Used(posting)));
        Assert.That(await Credit(account, NzdOf(500m), cash), Is.EqualTo(new AccountPostingOutcome.TryAgainLater()));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(500m), 1)));
    }

    [Test]
    public async Task Of_two_at_once_with_one_content_one_is_posted_and_the_other_told_so()
    {
        await OnTheSharedDatabase();
        var (cash, account, reference) = (await Cash(), await NewAccount(), NewReference());

        var outcomes = await AtOnce(account, Ask, Ask);

        var posting = (await Postings.Read(reference, CancellationToken.None))!;
        Assert.That(outcomes, Is.EquivalentTo(new[] { new AccountPostingOutcome.Posted(posting.Id, Today, Today), Again(posting) }));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(500m), 1)));

        Task<AccountPostingOutcome> Ask() => Credit(account, NzdOf(500m), cash, reference, lockTimeout: Patient);
    }

    [Test]
    public async Task Of_two_at_once_with_two_amounts_one_is_posted_and_the_other_refused()
    {
        await OnTheSharedDatabase();
        var (cash, account, reference) = (await Cash(), await NewAccount(), NewReference());

        var outcomes = await AtOnce(account, () => Ask(500m), () => Ask(400m));

        var posting = (await Postings.Read(reference, CancellationToken.None))!;
        Assert.That(outcomes, Is.EquivalentTo(new[] { new AccountPostingOutcome.Posted(posting.Id, Today, Today), Used(posting) }));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(posting.Lines[1].Amount, 1)));

        Task<AccountPostingOutcome> Ask(decimal amount) => Credit(account, NzdOf(amount), cash, reference, lockTimeout: Patient);
    }

    [Test]
    public async Task Of_two_at_once_to_two_accounts_one_is_posted_and_the_other_is_run_once_more_and_refused()
    {
        await OnTheSharedDatabase();
        var (cash, one, other, reference) = (await Cash(), await NewAccount(), await NewAccount(), NewReference());
        using var clock = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(() => Ask(one), () => Ask(other));

        var posting = (await Postings.Read(reference, CancellationToken.None))!;
        Assert.That(outcomes, Is.EquivalentTo(new[] { new AccountPostingOutcome.Posted(posting.Id, Today, Today), Used(posting) }));
        var wasPosted = outcomes[0] is AccountPostingOutcome.Posted ? one : other;
        Assert.That(await BalanceRow(wasPosted), Is.EqualTo(Holds(NzdOf(500m), 1)));
        Assert.That(await BalanceRow(wasPosted == one ? other : one), Is.EqualTo(AccountBalance.OfANewAccount(Nzd)));
        Assert.That(PostingLog.Entries.Select(entry => entry.Level), Is.EquivalentTo(new[] { LogLevel.Information, LogLevel.Warning }), "the one that was run once more logged once");

        Task<AccountPostingOutcome> Ask(AccountNumber account) =>
            AccountPostings(Patient, engineTime: clock).Credit(reference, account, NzdOf(500m), cash, null, null, AskedBy.Of("local"), CancellationToken.None);
    }

    [Test]
    public async Task Of_two_debits_at_once_that_the_account_covers_one_of_one_is_refused()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await AccountWith(NzdOf(100m)));

        var outcomes = await AtOnce(account, Ask, Ask);

        Assert.That(outcomes, Has.One.InstanceOf<AccountPostingOutcome.Posted>().And.One.EqualTo(Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(40m)))));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(40m), 2)));

        Task<AccountPostingOutcome> Ask() => Debit(account, NzdOf(60m), cash, lockTimeout: Patient);
    }

    [Test]
    public async Task Two_credits_at_once_are_both_posted_with_line_numbers_that_follow_each_other()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await AccountWith(NzdOf(100m)));

        var outcomes = await AtOnce(account, () => Ask(10m), () => Ask(20m));

        var numbers = new List<long>();
        foreach (var outcome in outcomes)
        {
            numbers.Add((await Posted(Task.FromResult(outcome))).Lines[1].LineNumber!.Value);
        }

        Assert.That(numbers, Is.EquivalentTo(new[] { 2, 3 }));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(130m), 3)));

        Task<AccountPostingOutcome> Ask(decimal amount) => Credit(account, NzdOf(amount), cash, lockTimeout: Patient);
    }
}
