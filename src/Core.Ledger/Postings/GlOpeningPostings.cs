using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Postings;

/// <summary>What the use case of the opening posting of a GL account gives (MG3 R9).</summary>
public abstract record GlOpeningPostingOutcome
{
    private GlOpeningPostingOutcome()
    {
    }

    /// <summary>The balance is in the books, booked on the business date.</summary>
    public sealed record Posted(PostingId PostingId, BusinessDate BookingDate) : GlOpeningPostingOutcome;

    /// <summary>The batch has brought this balance of the GL account before. Nothing is written.</summary>
    public sealed record AlreadyPosted(PostingId PostingId, BusinessDate BookingDate) : GlOpeningPostingOutcome;

    /// <summary>It is refused, for the day as at or for what the chart says. Nothing is written.</summary>
    public sealed record Refused(GlOpeningRefusal Reason) : GlOpeningPostingOutcome;

    /// <summary>The posting engine refused it: the batch has brought another balance of the GL account. Nothing is written.</summary>
    public sealed record RefusedByTheLedger(RefusalReason Reason) : GlOpeningPostingOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : GlOpeningPostingOutcome;
}

/// <summary>
/// The use case of the opening posting of a GL account that no account stands under (MG3 R9, ADR 0001 point 19): a balance that was kept elsewhere before comes
/// into the books, against the migration transit account that the caller names. It names no account and moves no kept balance. It is harmless to repeat by its
/// posting reference, which names the batch and the GL account. It is not reversed (R10).
/// </summary>
public sealed class GlOpeningPostings(ModuleTransactions transactions, BusinessDateTaking taking, PostingEngine engine, ILogger<GlOpeningPostings> logger)
{
    /// <summary>Makes the opening posting. Throws for a balance of zero.</summary>
    /// <param name="batch">The batch that brings the balance.</param>
    /// <param name="asAt">The day at whose close the balance was so.</param>
    /// <param name="glAccount">The GL account.</param>
    /// <param name="balance">Its balance, above zero when it lies on the side that raises the GL account.</param>
    /// <param name="migrationTransit">The migration transit account.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public async Task<GlOpeningPostingOutcome> Post(
        BatchNumber batch, BusinessDate asAt, GlAccountNumber glAccount, Money balance, GlAccountNumber migrationTransit, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(glAccount);
        ArgumentNullException.ThrowIfNull(balance);
        ArgumentNullException.ThrowIfNull(migrationTransit);
        ArgumentNullException.ThrowIfNull(askedBy);
        if (balance == Money.Zero(balance.Currency))
        {
            throw new ArgumentException("A GL account that brings no balance has no opening posting.", nameof(balance));
        }

        var reference = OpeningReferences.OfAGlAccount(batch, glAccount);
        var run = await transactions.RecordOnce(
            (transaction, token) => Record(transaction, reference, asAt, glAccount, balance, migrationTransit, askedBy, token), cancellationToken);
        var outcome = run is UseCaseOutcome<GlOpeningPostingOutcome>.Done { Value: var answer } ? answer : new GlOpeningPostingOutcome.TryAgainLater();
        switch (outcome)
        {
            case GlOpeningPostingOutcome.Posted posted:
                logger.LogInformation(
                    "Posted {PostingId}, {PostingReference}: an {PostingKind} of {LineCount} lines, booked on {BookingDate} with the value date {ValueDate}, which {AskedBy} asked for.",
                    posted.PostingId.Value, reference.Value, StoreWords.Of(PostingKind.Opening), GlOpening.LineCount, posted.BookingDate, posted.BookingDate, askedBy.Name);
                break;
            case GlOpeningPostingOutcome.Refused { Reason: var reason }:
                LogRefusal(LogLevel.Information, reference, reason.Word);
                break;
            case GlOpeningPostingOutcome.RefusedByTheLedger { Reason: var reason }:
                // Two balances of one GL account in one batch may be a mistake of the caller, so it is a warning, as for a GL posting (CL3 R23).
                LogRefusal(reason is RefusalReason.ReferenceUsed ? LogLevel.Warning : LogLevel.Information, reference, reason.Word);
                break;
        }

        return outcome;
    }

    private async Task<GlOpeningPostingOutcome> Record(
        ModuleTransaction transaction,
        PostingReference reference,
        BusinessDate asAt,
        GlAccountNumber glAccount,
        Money balance,
        GlAccountNumber migrationTransit,
        AskedBy askedBy,
        CancellationToken cancellationToken)
    {
        var took = await taking.Take(transaction, cancellationToken);
        await using var context = transaction.LedgerContext();
        var chart = await ChartOf(context, [glAccount, migrationTransit], cancellationToken);

        // What the batch has brought before is told whatever the business date and whatever the chart says of the request.
        if (!await context.Postings.AnyAsync(row => row.PostingReference == reference.Value, cancellationToken))
        {
            if (took is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
            {
                return new GlOpeningPostingOutcome.TryAgainLater();
            }

            if (!DayAsAt.IsTheDayBefore(asAt, businessDate))
            {
                return new GlOpeningPostingOutcome.Refused(new GlOpeningRefusal.NotTheDayBefore(businessDate));
            }

            if (GlOpening.ReasonToRefuse(glAccount, migrationTransit, balance.Currency, chart) is { } reason)
            {
                return new GlOpeningPostingOutcome.Refused(reason);
            }
        }

        var lines = GlOpening.Lines(chart[glAccount].Type, glAccount, migrationTransit, balance);
        var asked = new PostingAsked(reference, PostingKind.Opening, ValueDate: null, askedBy, Narrative: null, lines);
        return await engine.Post(transaction, asked, cancellationToken) switch
        {
            PostingOutcome.Posted posted => new GlOpeningPostingOutcome.Posted(posted.PostingId, posted.BookingDate),
            PostingOutcome.AlreadyPosted before => new GlOpeningPostingOutcome.AlreadyPosted(before.PostingId, before.BookingDate),
            PostingOutcome.Refused refused => new GlOpeningPostingOutcome.RefusedByTheLedger(refused.Reason),

            // The business date came to its end by the clock since it was taken.
            PostingOutcome.NotTakingBusiness => new GlOpeningPostingOutcome.TryAgainLater(),
            var other => throw new InvalidOperationException($"The posting engine gave {other}."),
        };
    }

    /// <summary>The GL accounts with these numbers, as far as the chart has them.</summary>
    private static async Task<Dictionary<GlAccountNumber, GlAccountContent>> ChartOf(LedgerDbContext context, IEnumerable<GlAccountNumber> numbers, CancellationToken cancellationToken)
    {
        var values = numbers.Select(number => number.Value).ToList();
        var rows = await context.GlAccounts.AsNoTracking().Where(row => values.Contains(row.GlAccountNumber)).ToListAsync(cancellationToken);
        return rows.ToDictionary(row => GlAccountNumber.Of(row.GlAccountNumber), row => row.Content());
    }

    private void LogRefusal(LogLevel level, PostingReference reference, string word) =>
        logger.Log(level, "Refused {PostingReference}: {RefusalReason}.", reference.Value, word);
}
