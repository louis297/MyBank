using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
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
    public Task<GlOpeningPostingOutcome> Post(
        BatchNumber batch, BusinessDate asAt, GlAccountNumber glAccount, Money balance, GlAccountNumber migrationTransit, AskedBy askedBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions}{taking}{engine}{logger}");
}
