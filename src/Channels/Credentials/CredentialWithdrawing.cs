using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Domain;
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
    public async Task<WithdrawOutcome> Withdraw(string credentialId, string operatorName, CancellationToken cancellationToken)
    {
        if (!CredentialId.TryOf(credentialId, out var id))
        {
            return WithdrawOutcome.NotACredentialId;
        }

        var outcome = await contexts.Run(
            async (context, token) =>
            {
                // The update names only a live credential, so nothing writes the two columns a second time. Of two
                // requests at once the second waits for the first, and then finds no live one.
                var written = await context.Credentials
                    .Where(row => row.CredentialId == id.Text && row.WithdrawnAt == null)
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(row => row.WithdrawnAt, time.GetUtcNow()).SetProperty(row => row.WithdrawnBy, operatorName), token);
                var customer = await context.Credentials.Where(row => row.CredentialId == id.Text).Select(row => row.CorporateCustomerId).SingleOrDefaultAsync(token);
                return (Outcome: customer is null ? WithdrawOutcome.UnknownCredential : written == 1 ? WithdrawOutcome.Withdrawn : WithdrawOutcome.AlreadyWithdrawn, Customer: customer);
            },
            cancellationToken);
        if (outcome is not UseCaseOutcome<(WithdrawOutcome Outcome, string? Customer)>.Done { Value: var (answer, whose) })
        {
            return WithdrawOutcome.TryAgainLater;
        }

        if (answer == WithdrawOutcome.Withdrawn)
        {
            logger.LogInformation("Withdrew the credential {CredentialId} of {CorporateCustomerId}, for {Operator}.", id.Text, whose, operatorName);
        }

        return answer;
    }
}
