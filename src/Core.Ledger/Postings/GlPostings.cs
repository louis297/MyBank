using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;

namespace MyBank.Core.Ledger.Postings;

/// <summary>What a use case of a GL posting gives (CL3 R20).</summary>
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
/// The two use cases of a posting that touches only GL accounts, which may go to the ledger directly (CL3 R20, ADR 0001 point 19). Each
/// runs the posting engine in a module transaction of its own. Neither can name an account.
/// </summary>
public sealed class GlPostings(ModuleTransactions transactions, PostingEngine engine, ILogger<GlPostings> logger)
{
    /// <summary>Makes a GL posting, whose kind is a movement.</summary>
    public async Task<GlPostingOutcome> Post(
        PostingReference reference, IReadOnlyList<PostingLine> lines, Narrative? narrative, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(askedBy);
        if (lines.Any(line => line.Account is not null))
        {
            throw new ArgumentException("A GL posting names no account.", nameof(lines));
        }

        var asked = new PostingAsked(reference, PostingKind.Movement, askedBy, narrative, lines);
        var outcome = Of(await transactions.RecordOnce((transaction, token) => engine.Post(transaction, asked, token), cancellationToken));
        if (outcome is GlPostingOutcome.Answered { Outcome: PostingOutcome.Posted posted })
        {
            logger.LogInformation(
                "Posted {PostingId}, {PostingReference}: a {PostingKind} of {LineCount} lines, booked on {BookingDate}, which {AskedBy} asked for.",
                posted.PostingId.Value,
                reference.Value,
                StoreWords.Of(posted.Kind),
                posted.LineCount,
                posted.BookingDate,
                askedBy.Name);
        }

        LogRefusal(outcome, reference);
        return outcome;
    }

    /// <summary>Makes the reversal of a posting, none of whose lines names an account.</summary>
    public async Task<GlPostingOutcome> Reverse(
        PostingReference reference, PostingId reverses, Narrative? narrative, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(reverses);
        ArgumentNullException.ThrowIfNull(askedBy);
        var asked = new ReversalAsked(reference, reverses, askedBy, narrative);
        var outcome = Of(await transactions.RecordOnce((transaction, token) => engine.Reverse(transaction, asked, token), cancellationToken));
        if (outcome is GlPostingOutcome.Answered { Outcome: PostingOutcome.Posted posted })
        {
            logger.LogInformation(
                "Posted {PostingId}, {PostingReference}, the reversal of {ReversesPostingId}: a {PostingKind} of {LineCount} lines, booked on {BookingDate}, which {AskedBy} asked for.",
                posted.PostingId.Value,
                reference.Value,
                reverses.Value,
                StoreWords.Of(posted.Kind),
                posted.LineCount,
                posted.BookingDate,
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
