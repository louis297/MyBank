using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Payments.Domain;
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

/// <summary>
/// The use case that issues a credential to a corporate customer (CH7 R15 and R16), in one transaction of the channels
/// module schema. It takes no lock of its own: the unique keys of the table decide between requests at once. It asks no backend.
/// </summary>
public sealed class CredentialIssuing(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time, ILogger<CredentialIssuing> logger)
{
    /// <summary>
    /// How many times a request begins again at most after another won a key. It loses one only to a request that has
    /// committed, and a corporate customer has two slots, so one request seldom loses more than twice.
    /// </summary>
    private const int Attempts = 5;

    public async Task<IssueOutcome> Issue(string corporateCustomerId, string requestId, string operatorName, CancellationToken cancellationToken)
    {
        if (!CorporateCustomerId.TryOf(corporateCustomerId, out var customer))
        {
            return new IssueOutcome.NotACorporateCustomerId();
        }

        if (!RequestId.TryOf(requestId, out var request))
        {
            return new IssueOutcome.NotARequestId();
        }

        var outcome = await Answer(customer, request, operatorName, cancellationToken);
        switch (outcome)
        {
            case IssueOutcome.Issued issued:
                logger.LogInformation("Issued the credential {CredentialId} to {CorporateCustomerId}, for {Operator}.", issued.Secret.Id, customer.Text, operatorName);
                break;
            case IssueOutcome.RequestIdReused:
                logger.LogWarning(
                    "{Operator} sent the request id {RequestId} again, to issue a credential to {CorporateCustomerId}. It issued one to another corporate customer.",
                    operatorName, request.Text, customer.Text);
                break;
            case IssueOutcome.TryAgainLater:
                logger.LogWarning("The credential of the request {RequestId} for {CorporateCustomerId} could not be issued now.", request.Text, customer.Text);
                break;
        }

        return outcome;
    }

    /// <summary>Runs the transaction. When a key refuses the row, another request wrote first, and this one begins again from its first read.</summary>
    private async Task<IssueOutcome> Answer(CorporateCustomerId customer, RequestId request, string operatorName, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            try
            {
                var outcome = await contexts.Run((context, token) => ReadAndWrite(context, customer, request, operatorName, token), cancellationToken);
                return outcome is UseCaseOutcome<IssueOutcome>.Done done ? done.Value : new IssueOutcome.TryAgainLater();
            }
            catch (DbUpdateException error) when (ModuleContexts<ChannelsDbContext>.LostAKey(error))
            {
            }
        }

        return new IssueOutcome.TryAgainLater();
    }

    private async Task<IssueOutcome> ReadAndWrite(
        ChannelsDbContext context, CorporateCustomerId customer, RequestId request, string operatorName, CancellationToken cancellationToken)
    {
        var before = await context.Credentials.AsNoTracking()
            .Where(row => row.RequestId == request.Text)
            .Select(row => new { row.CredentialId, row.CorporateCustomerId })
            .SingleOrDefaultAsync(cancellationToken);
        if (before is not null)
        {
            return string.Equals(before.CorporateCustomerId, customer.Text, StringComparison.Ordinal) && CredentialId.TryOf(before.CredentialId, out var id)
                ? new IssueOutcome.AlreadyIssued(id)
                : new IssueOutcome.RequestIdReused();
        }

        // A corporate customer is never removed, so its row needs no lock.
        if (!await context.CorporateCustomers.AnyAsync(row => row.CorporateCustomerId == customer.Text, cancellationToken))
        {
            return new IssueOutcome.UnknownCorporateCustomer();
        }

        var held = await context.Credentials
            .Where(row => row.CorporateCustomerId == customer.Text && row.WithdrawnAt == null)
            .Select(row => row.Slot)
            .ToListAsync(cancellationToken);
        byte[] free = [.. Slots.Except(held)];
        if (free.Length == 0)
        {
            return new IssueOutcome.TwoLive();
        }

        var secret = Secret.Make(RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(32));
        context.Credentials.Add(new CredentialRecord
        {
            CredentialId = secret.Id.Text,
            CorporateCustomerId = customer.Text,
            Slot = free[0],
            SecretHash = secret.Hash.ToBytes(),
            RequestId = request.Text,
            IssuedAt = time.GetUtcNow(),
            IssuedBy = operatorName,
        });
        await context.SaveChangesAsync(cancellationToken);
        return new IssueOutcome.Issued(secret);
    }

    /// <summary>The slots of a corporate customer's live credentials (R9).</summary>
    private static readonly byte[] Slots = [1, 2];
}
