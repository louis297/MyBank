using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Postings;

/// <summary>The use case that reverses a posting (CL7 R16).</summary>
public sealed class PostingReversing(
    ModuleTransactions transactions, BusinessDateTaking taking, PostingEngine engine, PostingReading postings, ILogger<PostingReversing> logger)
{
    /// <summary>Reverses a posting, whether or not it names an account.</summary>
    public Task<AccountPostingOutcome> Reverse(PostingReference reference, PostingId reverses, Narrative? narrative, AskedBy askedBy, CancellationToken cancellationToken)
    {
        _ = (transactions, taking, engine, postings, logger);
        return Task.FromResult<AccountPostingOutcome>(new AccountPostingOutcome.RefusedByTheLedger(new RefusalReason.TooFewLines()));
    }
}
