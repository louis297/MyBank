using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Postings;

/// <summary>What an account posting gives (CL7 R13). None of the answers holds a balance.</summary>
public abstract record AccountPostingOutcome
{
    private AccountPostingOutcome()
    {
    }

    /// <summary>It is posted, and the balance of each account that it names has moved.</summary>
    /// <param name="PostingId">The posting id.</param>
    /// <param name="BookingDate">The business date.</param>
    /// <param name="ValueDate">The date from which it counts.</param>
    public sealed record Posted(PostingId PostingId, BusinessDate BookingDate, BusinessDate ValueDate) : AccountPostingOutcome;

    /// <summary>The posting reference holds the posting that was asked for. Nothing moved.</summary>
    public sealed record AlreadyPosted(PostingId PostingId, BusinessDate BookingDate, BusinessDate ValueDate) : AccountPostingOutcome;

    /// <summary>It is refused for a reason of the bank's business. Nothing was written.</summary>
    public sealed record Refused(AccountPostingRefusal Reason) : AccountPostingOutcome;

    /// <summary>It is refused for a reason of bookkeeping, which is the ledger's, unchanged. Nothing was written.</summary>
    public sealed record RefusedByTheLedger(RefusalReason Reason) : AccountPostingOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : AccountPostingOutcome;

    /// <summary>What the posting engine answered, as an answer of Core.Accounts.</summary>
    internal static AccountPostingOutcome Of(PostingOutcome answer) => answer switch
    {
        PostingOutcome.Posted posted => new Posted(posted.PostingId, posted.BookingDate, posted.ValueDate),
        PostingOutcome.AlreadyPosted before => new AlreadyPosted(before.PostingId, before.BookingDate, before.ValueDate),
        PostingOutcome.Refused refused => new RefusedByTheLedger(refused.Reason),
        PostingOutcome.NotTakingBusiness => new TryAgainLater(),
        _ => throw new InvalidOperationException($"The posting engine gave {answer}."),
    };
}

/// <summary>
/// The use cases that post to accounts (CL7 R13), and with the reversal the only way to post to one. Each is one module transaction, in
/// which the posting is written and the balance of each account that it names is moved.
/// </summary>
/// <remarks>
/// A request under the reference of a posting is answered from that posting, whatever the state of the business date, whatever the account
/// holds by now, and whatever has become of the account.
/// </remarks>
public sealed class AccountPostings(
    ModuleTransactions transactions, BusinessDateTaking taking, PostingEngine engine, PostingReading postings, ILogger<AccountPostings> logger)
{
    /// <summary>Credits an account, from the other side: a GL account with no subledger, in the currency of the money.</summary>
    public Task<AccountPostingOutcome> Credit(
        PostingReference reference, AccountNumber account, Money amount, GlAccountNumber otherSide, Narrative? narrative, AskedBy askedBy, CancellationToken cancellationToken) =>
        Post(reference, AccountPosting.Credit(account, amount, otherSide), narrative, askedBy, cancellationToken);

    /// <summary>Debits an account, to the other side: a GL account with no subledger, in the currency of the money.</summary>
    public Task<AccountPostingOutcome> Debit(
        PostingReference reference, AccountNumber account, Money amount, GlAccountNumber otherSide, Narrative? narrative, AskedBy askedBy, CancellationToken cancellationToken) =>
        Post(reference, AccountPosting.Debit(account, amount, otherSide), narrative, askedBy, cancellationToken);

    /// <summary>Moves money from one account to another, in one posting.</summary>
    public Task<AccountPostingOutcome> Transfer(
        PostingReference reference, AccountNumber from, AccountNumber to, Money amount, Narrative? narrative, AskedBy askedBy, CancellationToken cancellationToken) =>
        Post(reference, AccountPosting.Transfer(from, to, amount), narrative, askedBy, cancellationToken);

    private async Task<AccountPostingOutcome> Post(
        PostingReference reference, AccountPosting posting, Narrative? narrative, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(askedBy);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, reference, posting, narrative, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<AccountPostingOutcome>.Done { Value: var outcome })
        {
            return new AccountPostingOutcome.TryAgainLater();
        }

        switch (outcome)
        {
            case AccountPostingOutcome.Posted posted:
                logger.LogInformation(
                    "Posted {PostingId}, {PostingReference}: a {AccountPosting} on {AccountNumbers}, booked on {BookingDate}, which {AskedBy} asked for.",
                    posted.PostingId.Value, reference.Value, posting.Word, string.Join(" and ", posting.Accounts), posted.BookingDate, askedBy.Name);
                break;
            case AccountPostingOutcome.Refused refused:
                logger.LogInformation("Refused the {AccountPosting} {PostingReference}: {Reason}.", posting.Word, reference.Value, refused.Reason.Word);
                break;
            case AccountPostingOutcome.RefusedByTheLedger refused:
                // A reference that is used with other content may be a mistake of a caller that makes references, so it is a warning.
                logger.Log(
                    refused.Reason is RefusalReason.ReferenceUsed ? LogLevel.Warning : LogLevel.Information,
                    "Refused the {AccountPosting} {PostingReference}: {Reason}.",
                    posting.Word,
                    reference.Value,
                    refused.Reason.Word);
                break;
        }

        return outcome;
    }

    private async Task<AccountPostingOutcome> Record(
        ModuleTransaction transaction, PostingReference reference, AccountPosting posting, Narrative? narrative, AskedBy askedBy, CancellationToken cancellationToken)
    {
        var took = await taking.Take(transaction, cancellationToken);
        await using var context = transaction.AccountsContext();

        // Nothing of an account changes but its balance row, which is read under its lock.
        var numbers = posting.Accounts.Select(number => number.Value).ToList();
        var rows = await context.Accounts.AsNoTracking().Where(row => numbers.Contains(row.AccountNumber)).ToListAsync(cancellationToken);
        var accounts = rows.ConvertAll(row => row.ToAPosting());
        var balances = await LockedBalances.Take(context, accounts.Select(account => account.Id), cancellationToken);
        var found = accounts.ToDictionary(account => account.Number, account => new FoundAccount(account, balances.Of(account.Id)));

        // Read after the locks: of two at once under one reference to one account, the second finds the posting of the first.
        if (await postings.Read(reference, cancellationToken) is { } holder)
        {
            if (posting.Accounts.Any(number => !found.ContainsKey(number)))
            {
                return new AccountPostingOutcome.RefusedByTheLedger(new RefusalReason.ReferenceUsed(holder.Id));
            }
        }
        else if (took is not TakeBusinessDateOutcome.Taken)
        {
            return new AccountPostingOutcome.TryAgainLater();
        }
        else if (posting.ReasonToRefuse(found) is { } reason)
        {
            return new AccountPostingOutcome.Refused(reason);
        }

        var lines = posting.Lines(found);
        var answer = await engine.Post(transaction, new PostingAsked(reference, PostingKind.Movement, askedBy, narrative, lines), cancellationToken);
        if (answer is PostingOutcome.Posted)
        {
            await balances.Move(lines, cancellationToken);
        }

        return AccountPostingOutcome.Of(answer);
    }
}
