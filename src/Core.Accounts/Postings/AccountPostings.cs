using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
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
}

/// <summary>The use cases that post to accounts (CL7 R13).</summary>
public sealed class AccountPostings(ModuleTransactions transactions, BusinessDateTaking taking, PostingEngine engine, ILogger<AccountPostings> logger)
{
    /// <summary>Credits an account, from the other side.</summary>
    public Task<AccountPostingOutcome> Credit(
        PostingReference reference, AccountNumber account, Money amount, GlAccountNumber otherSide, Narrative? narrative, AskedBy askedBy, CancellationToken cancellationToken)
    {
        _ = (transactions, taking, engine, logger);
        return Task.FromResult<AccountPostingOutcome>(new AccountPostingOutcome.RefusedByTheLedger(new RefusalReason.TooFewLines()));
    }
}
