using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Postings;

/// <summary>
/// The posting engine (CL3 R13 and R19): the only code of the bank that writes a posting. It works in the module transaction of the
/// use case that calls it, commits nothing and rolls nothing back, and logs nothing: that is for the use case, once its transaction
/// has committed. Every use case that calls it is run by <see cref="ModuleTransactions.RecordOnce{T}"/>, so that of two at once under
/// one posting reference the second is run again, and finds the posting of the first (R16).
/// </summary>
/// <remarks>
/// The operations take the date themselves, whatever their caller took before, and book on no other date: a caller gives no booking
/// date. The one that posts for a close is given the date that the run is closing, and holds it against the business date. A repeat is answered from the posting that exists, also when the core is not taking business (R15).
/// </remarks>
public sealed class PostingEngine(BusinessDateTaking taking, TimeProvider time)
{
    /// <summary>Records a posting whole or not at all.</summary>
    public async Task<PostingOutcome> Post(ModuleTransaction transaction, PostingAsked asked, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(asked);
        return await Post(transaction, asked, DatesOf(await taking.Take(transaction, cancellationToken)), cancellationToken);
    }

    /// <summary>
    /// Records a posting for the close of a business date (PE3 R6): the same, with the closing date taken in place of the business date. Only
    /// EOD posts so, and what a step calls for it.
    /// </summary>
    /// <param name="transaction">The module transaction of the caller.</param>
    /// <param name="asked">The posting.</param>
    /// <param name="closing">The business date that the caller's run is closing, on which the posting is booked.</param>
    /// <param name="cancellationToken">Ends the operation.</param>
    public async Task<PostingOutcome> PostForTheClose(ModuleTransaction transaction, PostingAsked asked, BusinessDate closing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(asked);
        return await Post(transaction, asked, DatesOf(await ClosingDateTaking.Take(transaction, closing, cancellationToken)), cancellationToken);
    }

    private async Task<PostingOutcome> Post(ModuleTransaction transaction, PostingAsked asked, TakenDates taken, CancellationToken cancellationToken)
    {
        await using var context = transaction.LedgerContext();
        if (await PostingUnder(asked.Reference, context, cancellationToken) is { } holder)
        {
            // A posting that is a reversal never has the content of a request to post.
            var isRepeat = holder.ReversesPostingId is null && Bookkeeping.IsSameContent(
                asked, holder.PostingKind, holder.BookingDate, holder.ValueDate, await context.LinesOf(holder.PostingId, cancellationToken));
            return Repeat(holder, isRepeat);
        }

        if (taken is not TakenDates.Of { Date: var businessDate, First: var first })
        {
            return ((TakenDates.None)taken).Answer;
        }

        var chart = await ChartOf(asked.Lines, context, cancellationToken);
        if (Bookkeeping.ReasonToRefuse(asked.Lines, asked.ValueDate, businessDate, first, chart.ToDictionary(pair => pair.Key, pair => pair.Value.Content())) is { } reason)
        {
            return new PostingOutcome.Refused(reason);
        }

        var posting = Row(asked.Reference, asked.Kind, businessDate, Bookkeeping.ValueDate(asked.ValueDate, businessDate), asked.AskedBy, asked.Narrative);
        return await Write(posting, asked.Lines, chart, context, cancellationToken);
    }

    /// <summary>
    /// Records the reversal of one posting: a posting of its kind and its value date, with its lines and the sides exchanged. The
    /// posting that is reversed stays as it is. The caller gives a line number for each line that names an account (CL7 R5). Numbers for
    /// other places are its mistake, and throw. The engine cannot tell whether a number is the next one of its account.
    /// </summary>
    public async Task<PostingOutcome> Reverse(ModuleTransaction transaction, ReversalAsked asked, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(asked);
        var taken = DatesOf(await taking.Take(transaction, cancellationToken));
        await using var context = transaction.LedgerContext();
        if (await PostingUnder(asked.Reference, context, cancellationToken) is { } holder)
        {
            return Repeat(holder, isRepeat: holder.ReversesPostingId == asked.Reverses.Value);
        }

        if (taken is not TakenDates.Of { Date: var businessDate })
        {
            return ((TakenDates.None)taken).Answer;
        }

        var reversed = await context.Postings.AsNoTracking().SingleOrDefaultAsync(row => row.PostingId == asked.Reverses.Value, cancellationToken);
        if (await ReasonNotToReverse(reversed, context, cancellationToken) is { } reason)
        {
            return new PostingOutcome.Refused(reason);
        }

        var lines = Bookkeeping.LinesOfAReversal(await context.LinesOf(reversed!.PostingId, cancellationToken), asked.LineNumbers)
            ?? throw new ArgumentException($"The line numbers are not for the lines of the posting {asked.Reverses} that name an account.", nameof(asked));
        var posting = Row(asked.Reference, reversed.PostingKind, businessDate, reversed.ValueDate, asked.AskedBy, asked.Narrative);
        posting.ReversesPostingId = reversed.PostingId;
        return await Write(posting, lines, await ChartOf(lines, context, cancellationToken), context, cancellationToken);
    }

    /// <summary>The posting that holds the reference, or null.</summary>
    private static Task<PostingRecord?> PostingUnder(PostingReference reference, LedgerDbContext context, CancellationToken cancellationToken) =>
        context.Postings.AsNoTracking().SingleOrDefaultAsync(row => row.PostingReference == reference.Value, cancellationToken);

    /// <summary>What a request is told whose reference a posting holds (R15).</summary>
    private static PostingOutcome Repeat(PostingRecord holder, bool isRepeat)
    {
        var id = PostingId.Of(holder.PostingId);
        return isRepeat
            ? new PostingOutcome.AlreadyPosted(id, holder.BookingDate, holder.ValueDate)
            : new PostingOutcome.Refused(new RefusalReason.ReferenceUsed(id));
    }

    private static TakenDates DatesOf(TakeBusinessDateOutcome outcome) => outcome switch
    {
        TakeBusinessDateOutcome.Taken taken => new TakenDates.Of(taken.Date, taken.First),
        TakeBusinessDateOutcome.NotTakingBusiness not => new TakenDates.None(new PostingOutcome.NotTakingBusiness(not.Reason)),
        _ => throw new InvalidOperationException($"Taking the business date gave {outcome}."),
    };

    private static TakenDates DatesOf(TakeClosingDateOutcome outcome) => outcome switch
    {
        TakeClosingDateOutcome.Taken taken => new TakenDates.Of(taken.Date, taken.First),
        TakeClosingDateOutcome.NotClosing not => new TakenDates.None(new PostingOutcome.NotClosing(not.Reason)),
        _ => throw new InvalidOperationException($"Taking the closing date gave {outcome}."),
    };

    private static async Task<RefusalReason?> ReasonNotToReverse(PostingRecord? posting, LedgerDbContext context, CancellationToken cancellationToken)
    {
        if (posting is null)
        {
            return new RefusalReason.UnknownPosting();
        }

        if (posting.ReversesPostingId is not null)
        {
            return new RefusalReason.IsAReversal();
        }

        var reversal = await context.Postings.AsNoTracking().SingleOrDefaultAsync(row => row.ReversesPostingId == posting.PostingId, cancellationToken);
        return reversal is null ? null : new RefusalReason.AlreadyReversed(PostingId.Of(reversal.PostingId));
    }

    /// <summary>The GL accounts of the chart that the lines name.</summary>
    private static async Task<Dictionary<GlAccountNumber, GlAccountRecord>> ChartOf(
        IEnumerable<PostingLine> lines, LedgerDbContext context, CancellationToken cancellationToken)
    {
        var numbers = lines.Select(line => line.GlAccount.Value).Distinct().ToList();
        var accounts = await context.GlAccounts.AsNoTracking().Where(row => numbers.Contains(row.GlAccountNumber)).ToListAsync(cancellationToken);
        return accounts.ToDictionary(row => GlAccountNumber.Of(row.GlAccountNumber));
    }

    private PostingRecord Row(PostingReference reference, PostingKind kind, BusinessDate bookingDate, BusinessDate valueDate, AskedBy askedBy, Narrative? narrative) => new()
    {
        PostingReference = reference.Value,
        PostingKind = kind,
        BookingDate = bookingDate,
        ValueDate = valueDate,
        RecordedAt = time.GetUtcNow(),
        AskedBy = askedBy.Name,
        Narrative = narrative?.Value,
    };

    /// <summary>Writes the posting, whose id the database gives, and then its lines at the places from 1.</summary>
    private static async Task<PostingOutcome> Write(
        PostingRecord posting, IReadOnlyList<PostingLine> lines, Dictionary<GlAccountNumber, GlAccountRecord> chart, LedgerDbContext context, CancellationToken cancellationToken)
    {
        context.Postings.Add(posting);
        await context.SaveChangesAsync(cancellationToken);
        context.PostingLines.AddRange(lines.Select((line, at) => new PostingLineRecord
        {
            PostingId = posting.PostingId,
            Place = at + 1,
            GlAccountId = chart[line.GlAccount].GlAccountId,
            Side = line.Side,
            Currency = line.Amount.Currency,
            Amount = line.Amount,
            HasSubledger = chart[line.GlAccount].HasSubledger,
            AccountId = line.Account?.Value,
            LineNumber = line.LineNumber?.Value,
        }));
        await context.SaveChangesAsync(cancellationToken);
        return new PostingOutcome.Posted(PostingId.Of(posting.PostingId), posting.BookingDate, posting.ValueDate, posting.PostingKind, lines.Count);
    }

    /// <summary>What taking a date gave: the date to book on and the first business date, or the answer when there is none to book on.</summary>
    private abstract record TakenDates
    {
        public sealed record Of(BusinessDate Date, BusinessDate First) : TakenDates;

        public sealed record None(PostingOutcome Answer) : TakenDates;
    }
}
