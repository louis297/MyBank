using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Postings;

/// <summary>What the posting engine answers, for a posting (CL3 R13) and for a reversal (R19).</summary>
public abstract record PostingOutcome
{
    private PostingOutcome()
    {
    }

    /// <summary>The posting is written. It is there for good once the caller's transaction has committed.</summary>
    /// <param name="PostingId">The id that the database gave it.</param>
    /// <param name="BookingDate">The business date.</param>
    /// <param name="ValueDate">The date from which it counts.</param>
    /// <param name="Kind">Its kind, which a reversal has from the posting that it reverses.</param>
    /// <param name="LineCount">How many lines it has.</param>
    public sealed record Posted(PostingId PostingId, BusinessDate BookingDate, BusinessDate ValueDate, PostingKind Kind, int LineCount) : PostingOutcome;

    /// <summary>
    /// The posting reference holds a posting with the content that was asked for: the request is a repeat, and is told what the first
    /// was (R15). Nothing is written.
    /// </summary>
    public sealed record AlreadyPosted(PostingId PostingId, BusinessDate BookingDate, BusinessDate ValueDate) : PostingOutcome;

    /// <summary>The core is not taking business. Nothing is written, and the use case gives its own caller "try again later".</summary>
    public sealed record NotTakingBusiness(NotTakingBusinessReason Reason) : PostingOutcome;

    /// <summary>A reason of bookkeeping. Nothing is written, and the posting reference is not used up.</summary>
    public sealed record Refused(RefusalReason Reason) : PostingOutcome;

    /// <summary>
    /// A line of the posting to reverse names an account. Nothing is written. Such a posting is reversed through Core.Accounts, from CL7
    /// on, which gives the lines their line numbers.
    /// </summary>
    public sealed record NamesAnAccount : PostingOutcome;
}
