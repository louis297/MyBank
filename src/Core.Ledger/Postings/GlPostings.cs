using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Postings;

/// <summary>What the use case of a GL posting gives (CL3 R20).</summary>
public abstract record GlPostingOutcome
{
    private GlPostingOutcome()
    {
    }

    /// <summary>What the posting engine answered. It is never that the core is not taking business.</summary>
    public sealed record Answered(PostingOutcome Outcome) : GlPostingOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : GlPostingOutcome;
}

/// <summary>
/// The use case of a posting that touches only GL accounts, which may go to the ledger directly (CL3 R20, ADR 0001 point 19). It runs the
/// posting engine in a module transaction of its own, and cannot name an account. A reversal is asked for at Core.Accounts (CL7 R6).
/// </summary>
public sealed class GlPostings(ModuleTransactions transactions, PostingEngine engine, ILogger<GlPostings> logger)
{
    /// <summary>Makes a GL posting, whose kind is a movement.</summary>
    /// <param name="reference">The posting reference.</param>
    /// <param name="lines">Its lines, none of which names an account.</param>
    /// <param name="valueDate">The date from which it counts, or none: the business date (CL4 R6).</param>
    /// <param name="narrative">A text for a person, or none.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public async Task<GlPostingOutcome> Post(
        PostingReference reference,
        IReadOnlyList<PostingLine> lines,
        BusinessDate? valueDate,
        Narrative? narrative,
        AskedBy askedBy,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(askedBy);
        if (lines.Any(line => line.Account is not null))
        {
            throw new ArgumentException("A GL posting names no account.", nameof(lines));
        }

        var asked = new PostingAsked(reference, PostingKind.Movement, valueDate, askedBy, narrative, lines);
        var outcome = Of(await transactions.RecordOnce((transaction, token) => engine.Post(transaction, asked, token), cancellationToken));
        if (outcome is GlPostingOutcome.Answered { Outcome: PostingOutcome.Posted posted })
        {
            logger.LogInformation(
                "Posted {PostingId}, {PostingReference}: a {PostingKind} of {LineCount} lines, booked on {BookingDate} with the value date {ValueDate}, which {AskedBy} asked for.",
                posted.PostingId.Value,
                reference.Value,
                StoreWords.Of(posted.Kind),
                posted.LineCount,
                posted.BookingDate,
                posted.ValueDate,
                askedBy.Name);
        }

        LogRefusal(outcome, reference);
        return outcome;
    }

    private static GlPostingOutcome Of(UseCaseOutcome<PostingOutcome> run) =>
        run is UseCaseOutcome<PostingOutcome>.Done { Value: var answer and not PostingOutcome.NotTakingBusiness }
            ? new GlPostingOutcome.Answered(answer)
            : new GlPostingOutcome.TryAgainLater();

    /// <summary>A reference that is used with other content may be a mistake of a caller that makes references, so it is a warning.</summary>
    private void LogRefusal(GlPostingOutcome outcome, PostingReference reference)
    {
        if (outcome is GlPostingOutcome.Answered { Outcome: PostingOutcome.Refused { Reason: var reason } })
        {
            logger.Log(
                reason is RefusalReason.ReferenceUsed ? LogLevel.Warning : LogLevel.Information,
                "Refused {PostingReference}: {RefusalReason}.",
                reference.Value,
                reason.Word);
        }
    }
}
