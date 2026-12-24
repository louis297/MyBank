using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Postings;

/// <summary>
/// The use case that reverses a posting, whether or not it names an account (CL7 R16): the one use case of the new core that does. A
/// reversal corrects the books of the bank, so it is not checked against what an account holds, and may leave one below zero. It is not
/// how money goes back to someone.
/// </summary>
public sealed class PostingReversing(
    ModuleTransactions transactions, BusinessDateTaking taking, PostingEngine engine, PostingReading postings, ILogger<PostingReversing> logger)
{
    private const string Word = "reversal";

    /// <summary>
    /// Reverses a posting by a new posting with its lines and the sides exchanged, and moves the balance of each account that it names.
    /// Every refusal is one of bookkeeping.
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
        // The engine says what a date that takes no business means for the request: a repeat is answered all the same.
        await taking.Take(transaction, cancellationToken);
        await using var context = transaction.AccountsContext();

        // Nothing of a posting ever changes, so it is read before the locks on the accounts that its lines name.
        var lines = await postings.Read(asked.Reverses, cancellationToken) is { } posting ? posting.Lines : [];
        var named = lines.Select(line => line.Account).ToList();
        var accounts = named.OfType<AccountId>().Distinct().ToList();
        var balances = await LockedBalances.Take(context, accounts, cancellationToken);
        var numbers = balances.NextLineNumbers(named);
        var answer = await engine.Reverse(transaction, asked with { LineNumbers = numbers }, cancellationToken);
        if (answer is not PostingOutcome.Posted)
        {
            return new Recorded(AccountPostingOutcome.Of(answer), []);
        }

        await balances.Move(Bookkeeping.LinesOfAReversal(lines, numbers)!, cancellationToken);
        return new Recorded(AccountPostingOutcome.Of(answer), await NumbersOf(accounts, context, cancellationToken));
    }

    /// <summary>The account numbers of the accounts, in their order.</summary>
    private static async Task<IReadOnlyList<string>> NumbersOf(List<AccountId> accounts, AccountsDbContext context, CancellationToken cancellationToken)
    {
        var ids = accounts.ConvertAll(account => account.Value);
        var numbers = await context.Accounts.AsNoTracking()
            .Where(row => ids.Contains(row.AccountId))
            .Select(row => new { row.AccountId, row.AccountNumber })
            .ToDictionaryAsync(row => row.AccountId, row => row.AccountNumber, cancellationToken);
        return ids.ConvertAll(id => numbers[id]);
    }

    /// <param name="Outcome">What the use case gives.</param>
    /// <param name="Accounts">The account numbers that a reversal which was posted names, for the log.</param>
    private sealed record Recorded(AccountPostingOutcome Outcome, IReadOnlyList<string> Accounts);
}
