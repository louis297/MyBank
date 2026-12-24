using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>What the tests that post to accounts share: accounts of the test's own, the use cases, and what they left in the books.</summary>
public abstract class AccountPostingFixture : AccountsFixture
{
    protected ListLogger<AccountPostings> PostingLog { get; } = new();

    protected static Money NzdOf(decimal amount) => Money.Of(amount, Nzd);

    /// <summary>A posting reference that no other test has.</summary>
    protected static PostingReference NewReference() => LedgerFixtures.PostingReference();

    /// <summary>Opens an account of the test's own, with no money.</summary>
    /// <param name="under">The liability that it stands under. None is one of its own.</param>
    /// <param name="currency">Its currency. None is NZD.</param>
    protected async Task<AccountNumber> NewAccount(GlAccountNumber? under = null, Currency? currency = null) =>
        await Account(new AccountContent(await Customer(), currency ?? Nzd, under ?? await Deposits(currency)));

    /// <summary>The account id of an account.</summary>
    protected async Task<AccountId> IdOf(AccountNumber number)
    {
        await using var context = Context();
        return AccountId.Of(context.Accounts.Single(row => row.AccountNumber == number.Value).AccountId);
    }

    /// <summary>The account as the read of an account gives it (CL2 R13).</summary>
    protected Task<Account?> ReadAccount(AccountNumber number, TimeSpan? lockTimeout = null) =>
        new AccountReading(AccountsStore.Contexts(Database.Core, lockTimeout)).Read(number, CancellationToken.None);

    protected PostingReading Postings => new(LedgerStore.Contexts(Database.Core));

    /// <summary>The use cases that post to accounts.</summary>
    /// <param name="lockTimeout">The lock time-out, when it is not the usual one.</param>
    /// <param name="engineTime">The clock of the posting engine, when it is not the clock of the test.</param>
    protected AccountPostings AccountPostings(TimeSpan? lockTimeout = null, TimeProvider? engineTime = null) =>
        new(Transactions(lockTimeout), Taking, new PostingEngine(Taking, engineTime ?? Clock), PostingLog);

    /// <summary>Credits an account, as <c>local</c>, under a new reference unless one is given.</summary>
    protected Task<AccountPostingOutcome> Credit(
        AccountNumber account, Money amount, GlAccountNumber from, PostingReference? reference = null, string? narrative = null, TimeSpan? lockTimeout = null) =>
        AccountPostings(lockTimeout).Credit(
            reference ?? NewReference(), account, amount, from, narrative is null ? null : Narrative.Of(narrative), AskedBy.Of("local"), CancellationToken.None);

    /// <summary>Holds that an account posting was posted, and gives the posting as the ledger reads it.</summary>
    protected async Task<Posting> Posted(Task<AccountPostingOutcome> asked)
    {
        var outcome = await asked;
        Assert.That(outcome, Is.InstanceOf<AccountPostingOutcome.Posted>());
        var posted = (AccountPostingOutcome.Posted)outcome;
        var posting = await Postings.Read(posted.PostingId, CancellationToken.None);
        Assert.That((posting?.BookingDate, posting?.ValueDate), Is.EqualTo((posted.BookingDate, posted.ValueDate)));
        return posting!;
    }

    protected static AccountPostingOutcome Refused(AccountPostingRefusal reason) => new AccountPostingOutcome.Refused(reason);

    protected static AccountPostingOutcome RefusedByTheLedger(RefusalReason reason) => new AccountPostingOutcome.RefusedByTheLedger(reason);

    /// <summary>The balance of a GL account as the books stand.</summary>
    protected async Task<Money> BalanceOf(GlAccountNumber account)
    {
        var ledger = LedgerStore.Contexts(Database.Core);
        var answer = await new GlAccountBalances(ledger, Chart, new BusinessDateReading(ledger, Calendar, Clock)).AsTheBooksStand(account, CancellationToken.None);
        return ((GlAccountBalanceAnswer.Found)answer).Balance;
    }

    /// <summary>A balance row that holds this.</summary>
    protected static AccountBalance Holds(Money kept, long lastLineNumber) => AccountBalance.Of(kept, lastLineNumber);
}
