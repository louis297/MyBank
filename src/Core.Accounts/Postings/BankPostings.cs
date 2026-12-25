using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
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
    public async Task<BankPostingsOutcome> Post(
        ModuleTransaction transaction, IReadOnlyList<BankPosting> asked, BusinessDate? closing, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(askedBy);
        HoldToAList(asked);
        if (await ReasonNotTo(transaction, closing, cancellationToken) is { } not)
        {
            return not;
        }

        await using var context = transaction.AccountsContext();
        var ids = asked.Select(its => its.Account.Value).Distinct().ToList();
        var rows = await context.Accounts.AsNoTracking().Where(row => ids.Contains(row.AccountId)).ToListAsync(cancellationToken);
        var accounts = rows.Select(row => row.ToAPosting()).ToDictionary(account => account.Id);
        var balances = await LockedBalances.Take(context, accounts.Keys, cancellationToken);
        var answers = new List<BankPostingAnswer>(asked.Count);
        foreach (var its in asked)
        {
            var found = accounts.TryGetValue(its.Account, out var account) ? new FoundAccount(account, balances.Of(account.Id)) : null;
            if (await Answer(transaction, its, found, balances, closing, askedBy, cancellationToken) is not { } answer)
            {
                return answers.Exists(before => before is BankPostingAnswer.Posted)
                    ? throw new InvalidOperationException("The business date came to its end while a list of bank postings was made. None of them may stay.")
                    : new BankPostingsOutcome.NotTakingBusiness(NotTakingBusinessReason.Due);
            }

            answers.Add(answer);
        }

        return new BankPostingsOutcome.Answered(answers);
    }

    private static void HoldToAList(IReadOnlyList<BankPosting> asked)
    {
        ArgumentNullException.ThrowIfNull(asked);
        if (asked.Count is 0 or > Most)
        {
            throw new ArgumentException($"A list of bank postings has 1 to {Most} of them, and not {asked.Count}.", nameof(asked));
        }

        if (asked.Zip(asked.Skip(1)).Any(two => two.First.Account.Value > two.Second.Account.Value))
        {
            throw new ArgumentException("Bank postings are given in ascending order of their account ids.", nameof(asked));
        }
    }

    /// <summary>Takes the date that they are booked on, and gives the answer for all when there is none.</summary>
    private async Task<BankPostingsOutcome?> ReasonNotTo(ModuleTransaction transaction, BusinessDate? closing, CancellationToken cancellationToken)
    {
        if (closing is { } date)
        {
            return await ClosingDateTaking.Take(transaction, date, cancellationToken) is TakeClosingDateOutcome.NotClosing not
                ? new BankPostingsOutcome.NotClosing(not.Reason)
                : null;
        }

        return await taking.Take(transaction, cancellationToken) is TakeBusinessDateOutcome.NotTakingBusiness none
            ? new BankPostingsOutcome.NotTakingBusiness(none.Reason)
            : null;
    }

    /// <summary>Makes one of them, or gives null when the core has stopped to take business since the date was taken: it had come to its end by the clock.</summary>
    private async Task<BankPostingAnswer?> Answer(
        ModuleTransaction transaction,
        BankPosting its,
        FoundAccount? found,
        LockedBalances balances,
        BusinessDate? closing,
        AskedBy askedBy,
        CancellationToken cancellationToken)
    {
        // Read after the lock, as for an account posting (CL7 R13): a request under the reference of a posting is answered from that posting.
        var holder = await postings.Read(transaction, its.Reference, cancellationToken);
        if (holder is null && its.ReasonToRefuse(found) is { } reason)
        {
            return new BankPostingAnswer.Refused(reason);
        }

        if (found is null)
        {
            return new BankPostingAnswer.RefusedByTheLedger(new RefusalReason.ReferenceUsed(holder!.Id));
        }

        var lines = its.Lines(found);
        var asked = new PostingAsked(its.Reference, its.Kind, ValueDate: null, askedBy, Narrative: null, lines);
        var answer = closing is { } date
            ? await engine.PostForTheClose(transaction, asked, date, cancellationToken)
            : await engine.Post(transaction, asked, cancellationToken);
        if (answer is PostingOutcome.Posted)
        {
            await balances.Move(lines, cancellationToken);
        }

        return answer switch
        {
            PostingOutcome.Posted posted => new BankPostingAnswer.Posted(posted.PostingId, posted.BookingDate),
            PostingOutcome.AlreadyPosted before => new BankPostingAnswer.AlreadyPosted(before.PostingId, before.BookingDate),
            PostingOutcome.Refused refused => new BankPostingAnswer.RefusedByTheLedger(refused.Reason),
            PostingOutcome.NotTakingBusiness => null,
            _ => throw new InvalidOperationException($"The posting engine gave {answer}."),
        };
    }
}
