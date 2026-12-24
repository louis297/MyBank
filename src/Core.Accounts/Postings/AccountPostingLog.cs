using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Accounts.Postings;

/// <summary>What the use cases that post log alike (CL7 R20), once the transaction has committed. No entry holds money or a narrative.</summary>
internal static class AccountPostingLog
{
    /// <summary>
    /// Logs a refusal, and nothing for another answer. A reference that is used with other content may be a mistake of a caller that makes
    /// references, so it is a warning.
    /// </summary>
    public static void Refusal(ILogger logger, string useCase, PostingReference reference, AccountPostingOutcome outcome)
    {
        var word = outcome switch
        {
            AccountPostingOutcome.Refused { Reason: var reason } => reason.Word,
            AccountPostingOutcome.RefusedByTheLedger { Reason: var reason } => reason.Word,
            _ => null,
        };
        if (word is not null)
        {
            logger.Log(
                outcome is AccountPostingOutcome.RefusedByTheLedger { Reason: RefusalReason.ReferenceUsed } ? LogLevel.Warning : LogLevel.Information,
                "Refused the {AccountPosting} {PostingReference}: {Reason}.",
                useCase,
                reference.Value,
                word);
        }
    }
}
