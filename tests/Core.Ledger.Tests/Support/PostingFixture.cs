using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests.Support;

/// <summary>What the tests that post share: GL accounts and lines of the test's own, and the posting engine in use cases of the test's own.</summary>
public abstract class PostingFixture : LedgerFixture
{
    protected static readonly Currency Nzd = Currency.FromCode("NZD");
    protected static readonly Currency Usd = Currency.FromCode("USD");
    protected static readonly Currency Jpy = Currency.FromCode("JPY");
    protected static readonly Currency Kwd = Currency.FromCode("KWD");

    /// <summary>An asset.</summary>
    protected Task<GlAccountNumber> Cash(Currency? currency = null) => Database.OpenGlAccount(GlAccountType.Asset, currency ?? Nzd, clock: Clock);

    /// <summary>An equity account.</summary>
    protected Task<GlAccountNumber> Capital(Currency? currency = null) => Database.OpenGlAccount(GlAccountType.Equity, currency ?? Nzd, clock: Clock);

    /// <summary>A liability that accounts stand under.</summary>
    protected Task<GlAccountNumber> Deposits() => Database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true, clock: Clock);

    protected static PostingLine Debit(GlAccountNumber account, decimal amount, Currency? currency = null) => PostingLine.Of(account, Side.Debit, Money.Of(amount, currency ?? Nzd));

    protected static PostingLine Credit(GlAccountNumber account, decimal amount, Currency? currency = null) => PostingLine.Of(account, Side.Credit, Money.Of(amount, currency ?? Nzd));

    /// <summary>A line that names an account.</summary>
    protected static PostingLine CreditOf(GlAccountNumber deposits, decimal amount, long account, long lineNumber) =>
        PostingLine.Of(deposits, Side.Credit, Money.Of(amount, Nzd), AccountId.Of(account), LineNumber.Of(lineNumber));

    /// <summary>A movement of these lines, under a new reference, that <c>local</c> asks for.</summary>
    protected static PostingAsked Asked(params PostingLine[] lines) => new(LedgerFixtures.PostingReference(), PostingKind.Movement, ValueDate: null, AskedBy.Of("local"), null, lines);

    protected PostingEngine Engine(TimeProvider? time = null) => new(Taking, time ?? Clock);

    /// <summary>Posts in a use case that does nothing else.</summary>
    protected async Task<PostingOutcome> Post(PostingAsked asked, TimeProvider? time = null) =>
        Done(await Transactions().RecordOnce((transaction, token) => Engine(time).Post(transaction, asked, token), CancellationToken.None));

    /// <summary>Posts, and holds that it was posted.</summary>
    protected async Task<PostingOutcome.Posted> Posted(PostingAsked asked)
    {
        var outcome = await Post(asked);
        Assert.That(outcome, Is.InstanceOf<PostingOutcome.Posted>());
        return (PostingOutcome.Posted)outcome;
    }

    /// <summary>Asks for the reversal of a posting, under a new reference, as <c>local</c>.</summary>
    /// <param name="reverses">The posting.</param>
    /// <param name="numbers">The line number of each line of the reversal that names an account, with its place.</param>
    protected static ReversalAsked Reversal(PostingId reverses, params (int Place, long Number)[] numbers) =>
        new(LedgerFixtures.PostingReference(), reverses, AskedBy.Of("local"), null) { LineNumbers = numbers.ToDictionary(its => its.Place, its => LineNumber.Of(its.Number)) };

    /// <summary>Reverses in a use case that does nothing else.</summary>
    protected async Task<PostingOutcome> Reverse(ReversalAsked asked, TimeProvider? time = null) =>
        Done(await Transactions().RecordOnce((transaction, token) => Engine(time).Reverse(transaction, asked, token), CancellationToken.None));

    /// <summary>Reverses, and holds that the reversal was posted.</summary>
    protected async Task<PostingOutcome.Posted> Reversed(ReversalAsked asked)
    {
        var outcome = await Reverse(asked);
        Assert.That(outcome, Is.InstanceOf<PostingOutcome.Posted>());
        return (PostingOutcome.Posted)outcome;
    }

    /// <summary>What a repeat of the posting is told.</summary>
    protected static PostingOutcome.AlreadyPosted Again(PostingOutcome.Posted posted) => new(posted.PostingId, posted.BookingDate, posted.ValueDate);

    /// <summary>What other content under the reference of the posting is told.</summary>
    protected static PostingOutcome Used(PostingOutcome.Posted posted) => new PostingOutcome.Refused(new RefusalReason.ReferenceUsed(posted.PostingId));

    protected PostingReading Postings => new(LedgerStore.Contexts(Database.Core));

    protected GlAccountBalances Balances => new(LedgerStore.Contexts(Database.Core), Chart, Reading);

    /// <summary>The balance of a GL account as the books stand.</summary>
    protected Task<GlAccountBalanceAnswer> Stands(GlAccountNumber account) => Balances.AsTheBooksStand(account, CancellationToken.None);

    /// <summary>The balance of a GL account as the books stood at the close of a date.</summary>
    protected Task<GlAccountBalanceAnswer> Stood(BusinessDate date, GlAccountNumber account) => Balances.AtTheCloseOf(date, account, CancellationToken.None);

    protected static T Done<T>(UseCaseOutcome<T> run)
    {
        Assert.That(run, Is.InstanceOf<UseCaseOutcome<T>.Done>());
        return ((UseCaseOutcome<T>.Done)run).Value;
    }

    /// <summary>The row of the posting under the reference, or null.</summary>
    protected async Task<PostingRecord?> Row(PostingReference reference)
    {
        await using var context = Context();
        return await context.Postings.AsNoTracking().SingleOrDefaultAsync(row => row.PostingReference == reference.Value);
    }

    /// <summary>The rows of the lines of a posting, by place.</summary>
    protected async Task<IReadOnlyList<PostingLineRecord>> LineRows(PostingId posting)
    {
        await using var context = Context();
        return await context.PostingLines.AsNoTracking().Where(row => row.PostingId == posting.Value).OrderBy(row => row.Place).ToListAsync();
    }

    /// <summary>How many lines there are against a GL account of the test's own.</summary>
    protected async Task<int> LinesAgainst(GlAccountNumber account)
    {
        await using var context = Context();
        return await context.PostingLines.CountAsync(line => context.GlAccounts.Any(row => row.GlAccountId == line.GlAccountId && row.GlAccountNumber == account.Value));
    }
}
