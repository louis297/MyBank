using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL5 R8 and R21: a posting that names a closed account is not reversed.</summary>
public sealed class ClosedAccountReversalTests : RestraintFixture
{
    private static AccountPostingOutcome Closed(AccountNumber account) => Refused(new AccountPostingRefusal.AccountClosed(account));

    [Test]
    public async Task The_reversal_of_a_posting_to_a_closed_account_is_refused_and_logged()
    {
        await OnTheSharedDatabase();
        var (account, credit) = await ClosedAccount(await Cash());

        await Refuses(Closed(account), reference => Reverse(credit.Id, reference), account);

        var (level, message) = ReversingLog.Entries.Select(entry => (entry.Level, entry.Message)).Single();
        Assert.That((level, message), Is.EqualTo((LogLevel.Information, message.Split(": ")[0] + ": accountClosed.")));
        Assert.That(message, Does.StartWith("Refused the reversal T-"));
    }

    [Test]
    public async Task The_reversal_of_a_transfer_names_the_first_of_its_accounts_that_is_closed()
    {
        await OnTheSharedDatabase();
        var (cash, from, to) = (await Cash(), await AccountWith(NzdOf(100m)), await NewAccount());
        var transfer = await Posted(Transfer(from, to, NzdOf(100m)));
        await Posted(Debit(to, NzdOf(100m), cash));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(to, AccountState.Closed));

        await Refuses(Closed(to), reference => Reverse(transfer.Id, reference), from, to);

        await Changed(AccountState.Open, AccountState.Closed, ChangeState(from, AccountState.Closed));
        await Refuses(Closed(from), reference => Reverse(transfer.Id, reference), from, to);
    }

    [Test]
    public async Task A_closed_account_is_told_before_the_ledgers_own_reasons()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();
        var credit = await Posted(Credit(account, NzdOf(100m), await Cash()));
        var reversal = await Posted(Reverse(credit.Id));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(account, AccountState.Closed));

        await Refuses(Closed(account), reference => Reverse(reversal.Id, reference), account);
        await Refuses(Closed(account), reference => Reverse(credit.Id, reference), account);
    }

    [Test]
    public async Task A_reversal_that_was_made_before_the_closing_is_told_so_again()
    {
        await OnTheSharedDatabase();
        var (cash, account, reference) = (await Cash(), await NewAccount(), NewReference());
        var (first, second) = (await Posted(Credit(account, NzdOf(100m), cash)), await Posted(Credit(account, NzdOf(50m), cash)));
        var reversal = await Posted(Reverse(first.Id, reference));
        await Posted(Debit(account, NzdOf(50m), cash));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(account, AccountState.Closed));

        Assert.That(await Reverse(first.Id, reference), Is.EqualTo(Again(reversal)));
        Assert.That(await Reverse(second.Id, reference), Is.EqualTo(Used(reversal)));
    }

    [Test]
    public async Task A_posting_that_names_no_closed_account_is_reversed_as_before()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        var credit = await Posted(Credit(account, NzdOf(100m), cash));
        await Placed(PlaceFreeze(account, FreezeBlocks.AllActivity));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));

        await Posted(Reverse(credit.Id));

        await Refuses(RefusedByTheLedger(new RefusalReason.UnknownPosting()), reference => Reverse(PostingId.Of(long.MaxValue), reference), account);
    }

    [Test]
    public async Task While_the_core_takes_no_business_a_new_reversal_is_to_be_tried_again_later_whatever_it_names()
    {
        await InFastForward();
        var (_, credit) = await ClosedAccount(await Cash());
        await StartAlone();

        Assert.That(await Reverse(credit.Id), Is.EqualTo(new AccountPostingOutcome.TryAgainLater()));
    }
}
