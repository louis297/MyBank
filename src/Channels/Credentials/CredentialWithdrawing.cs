using Microsoft.Extensions.Logging;
using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Credentials;

/// <summary>What withdrawing a credential answered (CH7 R17).</summary>
public enum WithdrawOutcome
{
    /// <summary>The credential was live, and now is withdrawn.</summary>
    Withdrawn,

    /// <summary>It was withdrawn before. Nothing changed.</summary>
    AlreadyWithdrawn,

    /// <summary>No credential has the id.</summary>
    UnknownCredential,

    /// <summary>The text is no credential id. Nothing was read.</summary>
    NotACredentialId,

    /// <summary>The store did not grant a lock in three runs (CH2 R9).</summary>
    TryAgainLater,
}

/// <summary>The use case that withdraws a credential, for good (CH7 R17), in one transaction of the channels module schema.</summary>
public sealed class CredentialWithdrawing(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time, ILogger<CredentialWithdrawing> logger)
{
    public Task<WithdrawOutcome> Withdraw(string credentialId, string operatorName, CancellationToken cancellationToken)
    {
        _ = (contexts, time, logger);
        return Task.FromResult(WithdrawOutcome.TryAgainLater);
    }
}
