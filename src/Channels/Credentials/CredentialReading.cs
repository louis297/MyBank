using Microsoft.EntityFrameworkCore;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Credentials;

/// <summary>What an operator may know of a credential (CH7 R19): never its secret, and not its hash.</summary>
public sealed record CredentialReport(string CredentialId, string IssuedBy, DateTimeOffset IssuedAt, string? WithdrawnBy, DateTimeOffset? WithdrawnAt);

/// <summary>What reading the credentials of a corporate customer answered (CH7 R19).</summary>
public abstract record ReadCredentialsOutcome
{
    private ReadCredentialsOutcome()
    {
    }

    /// <summary>Every credential of the corporate customer, live or withdrawn, the oldest first.</summary>
    public sealed record Found(IReadOnlyList<CredentialReport> Credentials) : ReadCredentialsOutcome;

    /// <summary>No corporate customer has the id.</summary>
    public sealed record UnknownCorporateCustomer : ReadCredentialsOutcome;

    /// <summary>The text is no corporate customer id. Nothing was read.</summary>
    public sealed record NotACorporateCustomerId : ReadCredentialsOutcome;
}

/// <summary>The use case that reads the credentials of a corporate customer (CH7 R19), in one statement and with no lock.</summary>
public sealed class CredentialReading(ModuleContexts<ChannelsDbContext> contexts)
{
    public async Task<ReadCredentialsOutcome> Read(string corporateCustomerId, CancellationToken cancellationToken)
    {
        if (!CorporateCustomerId.TryOf(corporateCustomerId, out var id))
        {
            return new ReadCredentialsOutcome.NotACorporateCustomerId();
        }

        await using var context = contexts.Create();
        var found = await context.CorporateCustomers.AsNoTracking()
            .Where(customer => customer.CorporateCustomerId == id.Text)
            .Select(customer => new
            {
                customer.CorporateCustomerId,
                Credentials = context.Credentials
                    .Where(row => row.CorporateCustomerId == customer.CorporateCustomerId)
                    .OrderBy(row => row.IssuedAt).ThenBy(row => row.CredentialId)
                    .Select(row => new CredentialReport(row.CredentialId, row.IssuedBy, row.IssuedAt, row.WithdrawnBy, row.WithdrawnAt))
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return found is null ? new ReadCredentialsOutcome.UnknownCorporateCustomer() : new ReadCredentialsOutcome.Found(found.Credentials);
    }
}
