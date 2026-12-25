using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Postings;

/// <summary>What the operation of the bank's own postings gave (PE2 R11).</summary>
public abstract record BankPostingsOutcome
{
    private BankPostingsOutcome()
    {
    }

    /// <summary>Each was answered by itself.</summary>
    /// <param name="Answers">One answer for each bank posting, in their order.</param>
    public sealed record Answered(IReadOnlyList<BankPostingAnswer> Answers) : BankPostingsOutcome;

    /// <summary>The core is not taking business. Nothing was written.</summary>
    public sealed record NotTakingBusiness(NotTakingBusinessReason Reason) : BankPostingsOutcome;

    /// <summary>The date that they were to be booked on is not closing. Nothing was written.</summary>
    public sealed record NotClosing(NotClosingReason Reason) : BankPostingsOutcome;
}

/// <summary>What one bank posting was answered (PE2 R11).</summary>
public abstract record BankPostingAnswer
{
    private BankPostingAnswer()
    {
    }

    /// <summary>It is posted, and the balance of its account has moved. Both stay when the transaction of the caller commits.</summary>
    public sealed record Posted(PostingId PostingId, BusinessDate BookingDate) : BankPostingAnswer;

    /// <summary>The posting reference holds the posting that was asked for. Nothing moved.</summary>
    public sealed record AlreadyPosted(PostingId PostingId, BusinessDate BookingDate) : BankPostingAnswer;

    /// <summary>It is refused for a reason of the bank's business. Nothing of it was written.</summary>
    public sealed record Refused(BankPostingRefusal Reason) : BankPostingAnswer;

    /// <summary>It is refused for a reason of bookkeeping, which is the ledger's, unchanged. Nothing of it was written.</summary>
    public sealed record RefusedByTheLedger(RefusalReason Reason) : BankPostingAnswer;
}

/// <summary>
/// The one way by which the bank's own postings reach accounts (PE2 R11, ADR 0009 point 26): what the bank owes a customer, and what it withholds from
/// that. It works in the module transaction of its caller, commits nothing, rolls nothing back and logs nothing. Only Core.Interest calls it.
/// </summary>
/// <remarks>
/// The answer of one bank posting does not stop the next: its caller decides what an answer means. The caller is run by
/// <see cref="ModuleTransactions.RecordOnce{T}"/>, as whoever calls the posting engine is.
/// </remarks>
public sealed class BankPostings(BusinessDateTaking taking, PostingEngine engine, PostingReading postings)
{
    /// <summary>How many it is given at most.</summary>
    public const int Most = 1_000;

    /// <summary>Makes the bank postings, one after the other.</summary>
    /// <param name="transaction">The module transaction of the caller.</param>
    /// <param name="asked">
    /// The bank postings, from 1 to <see cref="Most"/>, in ascending order of their account ids, and those of one account in the order in which they are to be
    /// posted.
    /// </param>
    /// <param name="closing">The business date that the caller's run of EOD is closing, on which they are booked; or none, and they are booked on the business date.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the operation.</param>
    public Task<BankPostingsOutcome> Post(
        ModuleTransaction transaction, IReadOnlyList<BankPosting> asked, BusinessDate? closing, AskedBy askedBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{taking} {engine} {postings}");
}
