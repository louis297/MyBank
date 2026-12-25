using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Postings;

/// <summary>
/// The use case that reverses a posting, whether or not it names an account (CL7 R16, CL5 R8): the one use case of the new core that does. A
/// reversal corrects the books of the bank, so it is not checked against what an account has available, and may leave one below zero; and
/// neither an account freeze nor a dormant account stands in its way. A closed account does, for good, and so does a posting that is one of the bank's
/// own and no movement (PE2 R12). It is not how money goes back to someone.
/// </summary>
public sealed class PostingReversing(
    ModuleTransactions transactions, BusinessDateTaking taking, PostingEngine engine, PostingReading postings, ILogger<PostingReversing> logger)
{
    private const string Word = "reversal";

    /// <summary>
    /// Reverses a posting by a new posting with its lines and the sides exchanged, and moves the balance of each account that it names.
    /// Two refusals are not of bookkeeping: the posting is no movement, and an account which it names is closed.
    /// </summary>
    public async Task<AccountPostingOutcome> Reverse(
        PostingReference reference, PostingId reverses, Narrative? narrative, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(reverses);
        ArgumentNullException.ThrowIfNull(askedBy);
        var asked = new ReversalAsked(reference, reverses, askedBy, narrative);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, asked, token), cancellationToken);
        if (run is not UseCaseOutcome<Recorded>.Done { Value: var (outcome, accounts) })
        {
            return new AccountPostingOutcome.TryAgainLater();
        }

        if (outcome is AccountPostingOutcome.Posted posted)
        {
            if (accounts.Count > 0)
            {
                logger.LogInformation(
                    "Posted {PostingId}, {PostingReference}: a {AccountPosting} of the posting {ReversesPostingId} on {AccountNumbers}, booked on {BookingDate} with the value date {ValueDate}, which {AskedBy} asked for.",
                    posted.PostingId.Value,
                    reference.Value,
                    Word,
                    reverses.Value,
                    string.Join(" and ", accounts),
                    posted.BookingDate,
                    posted.ValueDate,
                    askedBy.Name);
            }
            else
            {
                logger.LogInformation(
                    "Posted {PostingId}, {PostingReference}: a {AccountPosting} of the posting {ReversesPostingId}, booked on {BookingDate} with the value date {ValueDate}, which {AskedBy} asked for.",
                    posted.PostingId.Value, reference.Value, Word, reverses.Value, posted.BookingDate, posted.ValueDate, askedBy.Name);
            }
        }

        AccountPostingLog.Refusal(logger, Word, reference, outcome);
        return outcome;
    }

    private async Task<Recorded> Record(ModuleTransaction transaction, ReversalAsked asked, CancellationToken cancellationToken)
    {
        var took = await taking.Take(transaction, cancellationToken);
        await using var context = transaction.AccountsContext();

        // Nothing of a posting ever changes, so it is read before the locks on the accounts that its lines name.
        var posting = await postings.Read(transaction, asked.Reverses, cancellationToken);
        var lines = posting?.Lines ?? [];
        var named = lines.Select(line => line.Account).ToList();
        var ids = named.OfType<AccountId>().Distinct().ToList();
        var balances = await LockedBalances.Take(context, ids, cancellationToken);
        var accounts = await Found(ids, balances, context, cancellationToken);

        // Read after the locks. A reversal that was made before its account was closed is told so again, which is the engine's to say.
        if (await postings.Read(transaction, asked.Reference, cancellationToken) is null)
        {
            if (took is not TakeBusinessDateOutcome.Taken)
            {
                return new Recorded(new AccountPostingOutcome.TryAgainLater(), []);
            }

            // The engine reads in the transaction, and would find a posting that was recorded since the read above, with no lock taken and
            // no line number given for it. So a posting that was not there is unknown to this reversal (CL7 R16).
            if (posting is null)
            {
                return new Recorded(new AccountPostingOutcome.RefusedByTheLedger(new RefusalReason.UnknownPosting()), []);
            }

            if (AccountPosting.ReasonToRefuseAReversal(posting.Kind, accounts) is { } reason)
            {
                return new Recorded(new AccountPostingOutcome.Refused(reason), []);
            }
        }

        var numbers = balances.NextLineNumbers(named);
        var answer = await engine.Reverse(transaction, asked with { LineNumbers = numbers }, cancellationToken);
        if (answer is not PostingOutcome.Posted)
        {
            return new Recorded(AccountPostingOutcome.Of(answer), []);
        }

        await balances.Move(Bookkeeping.LinesOfAReversal(lines, numbers)!, cancellationToken);
        return new Recorded(AccountPostingOutcome.Of(answer), accounts.ConvertAll(its => its.Account.Number.Value));
    }

    /// <summary>The accounts that have the ids, in their order, each with its balance as it was locked.</summary>
    private static async Task<List<FoundAccount>> Found(List<AccountId> ids, LockedBalances balances, AccountsDbContext context, CancellationToken cancellationToken)
    {
        var values = ids.ConvertAll(id => id.Value);
        var rows = await context.Accounts.AsNoTracking().Where(row => values.Contains(row.AccountId)).ToDictionaryAsync(row => row.AccountId, cancellationToken);
        return ids.ConvertAll(id => new FoundAccount(rows[id.Value].ToAPosting(), balances.Of(id)));
    }

    /// <param name="Outcome">What the use case gives.</param>
    /// <param name="Accounts">The account numbers that a reversal which was posted names, for the log.</param>
    private sealed record Recorded(AccountPostingOutcome Outcome, IReadOnlyList<string> Accounts);
}
