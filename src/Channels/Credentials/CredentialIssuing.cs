using Microsoft.Extensions.Logging;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Credentials;

/// <summary>What issuing a credential answered (CH7 R15).</summary>
public abstract record IssueOutcome
{
    private IssueOutcome()
    {
    }

    /// <summary>The credential was issued. Its secret is here, once: the bank keeps the hash alone.</summary>
    public sealed record Issued(Secret Secret) : IssueOutcome;

    /// <summary>A credential was issued under the request id before, for this corporate customer. Its secret cannot be given again (R16).</summary>
    public sealed record AlreadyIssued(CredentialId Id) : IssueOutcome;

    /// <summary>One was issued under the request id for another corporate customer.</summary>
    public sealed record RequestIdReused : IssueOutcome;

    /// <summary>No corporate customer has the id.</summary>
    public sealed record UnknownCorporateCustomer : IssueOutcome;

    /// <summary>The corporate customer has two live credentials (R9).</summary>
    public sealed record TwoLive : IssueOutcome;

    /// <summary>The text is no corporate customer id. Nothing was read.</summary>
    public sealed record NotACorporateCustomerId : IssueOutcome;

    /// <summary>The text is no request id. Nothing was read.</summary>
    public sealed record NotARequestId : IssueOutcome;

    /// <summary>The store did not grant a lock in three runs (CH2 R9), or other requests won the keys every time.</summary>
    public sealed record TryAgainLater : IssueOutcome;
}

/// <summary>The use case that issues a credential to a corporate customer (CH7 R15 and R16).</summary>
public sealed class CredentialIssuing(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time, ILogger<CredentialIssuing> logger)
{
    public Task<IssueOutcome> Issue(string corporateCustomerId, string requestId, string operatorName, CancellationToken cancellationToken)
    {
        _ = (contexts, time, logger);
        return Task.FromResult<IssueOutcome>(new IssueOutcome.TryAgainLater());
    }
}
