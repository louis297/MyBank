using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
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
using MyBank.Platform;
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
    /// <param name="under">The liability that it stands under, by a plain product of its own. None is one of its own.</param>
    /// <param name="currency">Its currency. None is NZD.</param>
    protected async Task<AccountNumber> NewAccount(GlAccountNumber? under = null, Currency? currency = null) =>
        await Account(new AccountContent(await Customer(), await Product(currency, under)));

    /// <summary>Opens an account of the test's own, with no money, under a plain product of its own with a dormancy period of so many days.</summary>
    protected async Task<AccountNumber> UnderAPeriodOf(int days) => await Account(new AccountContent(await Customer(), await Product(dormancyPeriod: days)));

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

    /// <summary>
    /// The ledger's read of a posting over a database that is not there: a connection of its own cannot be opened. It reads only where it is
    /// given the module transaction of its caller.
    /// </summary>
    protected PostingReading PostingsWithNoConnection =>
        new(LedgerStore.Contexts(new SqlConnectionStringBuilder(Database.Core) { InitialCatalog = "MyBankTest_NotThere", ConnectTimeout = 5 }.ConnectionString));

    /// <summary>The use cases that post to accounts.</summary>
    /// <param name="lockTimeout">The lock time-out, when it is not the usual one.</param>
    /// <param name="engineTime">The clock of the posting engine, when it is not the clock of the test.</param>
    /// <param name="taking">What takes the business date, when it is not that of the test.</param>
    protected AccountPostings AccountPostings(TimeSpan? lockTimeout = null, TimeProvider? engineTime = null, BusinessDateTaking? taking = null) =>
        new(Transactions(lockTimeout), taking ?? Taking, new PostingEngine(Taking, engineTime ?? Clock), Postings, PostingLog);

    /// <summary>Credits an account, as <c>local</c>, under a new reference unless one is given.</summary>
    protected Task<AccountPostingOutcome> Credit(
        AccountNumber account,
        Money amount,
        GlAccountNumber from,
        PostingReference? reference = null,
        string? narrative = null,
        TimeSpan? lockTimeout = null,
        BusinessDate? valueDate = null) =>
        AccountPostings(lockTimeout).Credit(
            reference ?? NewReference(), account, amount, from, valueDate, narrative is null ? null : Narrative.Of(narrative), AskedBy.Of("local"), CancellationToken.None);

    /// <summary>Debits an account, as <c>local</c>, under a new reference unless one is given.</summary>
    protected Task<AccountPostingOutcome> Debit(
        AccountNumber account,
        Money amount,
        GlAccountNumber to,
        PostingReference? reference = null,
        string? narrative = null,
        TimeSpan? lockTimeout = null,
        BusinessDate? valueDate = null) =>
        AccountPostings(lockTimeout).Debit(
            reference ?? NewReference(), account, amount, to, valueDate, narrative is null ? null : Narrative.Of(narrative), AskedBy.Of("local"), CancellationToken.None);

    /// <summary>Moves money between two accounts, as <c>local</c>, under a new reference unless one is given.</summary>
    protected Task<AccountPostingOutcome> Transfer(
        AccountNumber from,
        AccountNumber to,
        Money amount,
        PostingReference? reference = null,
        string? narrative = null,
        TimeSpan? lockTimeout = null,
        BusinessDate? valueDate = null) =>
        AccountPostings(lockTimeout).Transfer(
            reference ?? NewReference(), from, to, amount, valueDate, narrative is null ? null : Narrative.Of(narrative), AskedBy.Of("local"), CancellationToken.None);

    protected ListLogger<PostingReversing> ReversingLog { get; } = new();

    /// <summary>Reverses a posting, as <c>local</c>, under a new reference unless one is given.</summary>
    protected Task<AccountPostingOutcome> Reverse(PostingId posting, PostingReference? reference = null, string? narrative = null, TimeSpan? lockTimeout = null) =>
        new PostingReversing(Transactions(lockTimeout), Taking, new PostingEngine(Taking, Clock), Postings, ReversingLog).Reverse(
            reference ?? NewReference(), posting, narrative is null ? null : Narrative.Of(narrative), AskedBy.Of("local"), CancellationToken.None);

    /// <summary>Makes a GL posting of the test's own, from one GL account to another.</summary>
    protected async Task<Posting> GlPosting(GlAccountNumber from, GlAccountNumber to, Money amount, BusinessDate? valueDate = null)
    {
        var outcome = await new GlPostings(Transactions(), new PostingEngine(Taking, Clock), NullLogger<GlPostings>.Instance).Post(
            NewReference(), [PostingLine.Of(to, Side.Debit, amount), PostingLine.Of(from, Side.Credit, amount)], valueDate, null, AskedBy.Of("local"), CancellationToken.None);
        return (await Postings.Read(((PostingOutcome.Posted)((GlPostingOutcome.Answered)outcome).Outcome).PostingId, CancellationToken.None))!;
    }

    /// <summary>
    /// Makes a posting of the bank's own of the test's own (PE2 R14, PE4 R6): an interest payment of 1.00 into an account, a tax of 1.00 from one, or an accrual of
    /// 1.00, which names none.
    /// </summary>
    protected async Task<Posting> OfTheBanksOwn(PostingKind kind, AccountNumber account)
    {
        PostsInterestAlone = true;
        var (payable, engine) = (await Database.OpenGlAccount(GlAccountType.Liability, Nzd, clock: Clock), new PostingEngine(Taking, Clock));
        if (kind is PostingKind.Interest or PostingKind.Tax)
        {
            var asked = BankPosting.Of(NewReference(), kind, await IdOf(account), kind == PostingKind.Tax ? Side.Debit : Side.Credit, NzdOf(1m), payable);
            var paid = await Transactions().RecordOnce((transaction, token) => new BankPostings(Taking, engine, Postings).Post(transaction, [asked], null, AskedBy.Of("eod"), token), CancellationToken.None);
            Assert.That(paid, Is.InstanceOf<UseCaseOutcome<BankPostingsOutcome>.Done>());
            return (await Postings.Read(asked.Reference, CancellationToken.None))!;
        }

        var expense = await Database.OpenGlAccount(GlAccountType.Expense, Nzd, clock: Clock);
        var accrual = new PostingAsked(
            NewReference(), kind, null, AskedBy.Of("eod"), null, [PostingLine.Of(expense, Side.Debit, NzdOf(1m)), PostingLine.Of(payable, Side.Credit, NzdOf(1m))]);
        await Transactions().RecordOnce((transaction, token) => engine.Post(transaction, accrual, token), CancellationToken.None);
        return (await Postings.Read(accrual.Reference, CancellationToken.None))!;
    }

    /// <summary>Holds that an account posting is refused for this reason, and leaves no posting and each of the balances as it was.</summary>
    protected async Task Refuses(AccountPostingOutcome refusal, Func<PostingReference, Task<AccountPostingOutcome>> asked, params AccountNumber[] accounts)
    {
        var (reference, before) = (NewReference(), await Balances());
        Assert.That(await asked(reference), Is.EqualTo(refusal));
        Assert.That(await Postings.Read(reference, CancellationToken.None), Is.Null);
        Assert.That(await Balances(), Is.EqualTo(before));

        async Task<List<AccountBalance?>> Balances()
        {
            var balances = new List<AccountBalance?>();
            foreach (var account in accounts)
            {
                balances.Add(await BalanceRow(account));
            }

            return balances;
        }
    }

    /// <summary>Opens an account of the test's own that was credited with this (R23).</summary>
    protected Task<AccountNumber> AccountWith(Money money, GlAccountNumber? under = null, GlAccountNumber? from = null) =>
        Database.OpenAccountWith(money, under: under, from: from, clock: Clock);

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

    /// <summary>What a repeat of the posting is told.</summary>
    protected static AccountPostingOutcome Again(Posting posting) => new AccountPostingOutcome.AlreadyPosted(posting.Id, posting.BookingDate, posting.ValueDate);

    /// <summary>What other content under the reference of the posting is told.</summary>
    protected static AccountPostingOutcome Used(Posting posting) => RefusedByTheLedger(new RefusalReason.ReferenceUsed(posting.Id));

    /// <summary>
    /// Begins two postings to an account, and lets them go on once both wait for its balance row: neither has looked for a posting under
    /// its reference.
    /// </summary>
    protected async Task<AccountPostingOutcome[]> AtOnce(AccountNumber account, Func<Task<AccountPostingOutcome>> one, Func<Task<AccountPostingOutcome>> other)
    {
        Task<AccountPostingOutcome>[] both;
        await using (var held = await HeldBalance.AsAPosting(Database, account))
        {
            both = [one(), other()];
            await held.UntilWaiting(2, both);
        }

        return await Task.WhenAll(both);
    }

    /// <summary>The balance of a GL account as the books stand.</summary>
    protected async Task<Money> BalanceOf(GlAccountNumber account)
    {
        var ledger = LedgerStore.Contexts(Database.Core);
        var answer = await new GlAccountBalances(ledger, Chart, new BusinessDateReading(ledger, Calendar, Clock)).AsTheBooksStand(account, CancellationToken.None);
        return ((GlAccountBalanceAnswer.Found)answer).Balance;
    }

    /// <summary>The read of the balance of an account on a value date (CL4 R12).</summary>
    protected ValueDateBalanceReading ValueDateBalances(TimeSpan? lockTimeout = null)
    {
        var ledger = LedgerStore.Contexts(Database.Core, lockTimeout);
        return new(AccountsStore.Contexts(Database.Core, lockTimeout), new AccountSumsReading(ledger, new BusinessDateReading(ledger, Calendar, Clock)));
    }

    /// <summary>What the read answers of an account on a value date, as the books stand, or as they stood at the close of a business date.</summary>
    protected Task<ValueDateBalanceAnswer> AnswerOn(BusinessDate valueDate, AccountNumber account, BusinessDate? closed = null) =>
        closed is { } date
            ? ValueDateBalances().AtTheCloseOf(date, account, valueDate, CancellationToken.None)
            : ValueDateBalances().AsTheBooksStand(account, valueDate, CancellationToken.None);

    /// <summary>The balances of an account in NZD on each of these value dates.</summary>
    protected async Task<decimal[]> BalancesOn(AccountNumber account, IEnumerable<int> days, int? closed = null)
    {
        var balances = new List<decimal>();
        foreach (var day in days)
        {
            var answer = await AnswerOn(First.AddDays(day - 1), account, closed is { } close ? First.AddDays(close - 1) : null);
            Assert.That(answer, Is.InstanceOf<ValueDateBalanceAnswer.Found>());
            balances.Add(((ValueDateBalanceAnswer.Found)answer).Balance.Amount);
        }

        return [.. balances];
    }

    /// <summary>A balance row that holds this.</summary>
    /// <param name="kept">The kept balance.</param>
    /// <param name="lastLineNumber">The last line number.</param>
    /// <param name="unusedSince">The date since which the account is unused (PE5 R5). None is the business date on which the test's database stands.</param>
    protected AccountBalance Holds(Money kept, long lastLineNumber, BusinessDate? unusedSince = null) => AccountBalance.Of(kept, lastLineNumber, unusedSince ?? BusinessDateNow);

    /// <summary>The balance row of an account that was just opened.</summary>
    protected AccountBalance HoldsNothing(Currency? currency = null) => AccountBalance.OfANewAccount(currency ?? Nzd, BusinessDateNow);
}
