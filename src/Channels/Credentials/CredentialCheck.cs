using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using MyBank.Channels.Domain;
using MyBank.Channels.Frame;
using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Credentials;

/// <summary>
/// The credential check of the bank (CH7 R10 to R14): exactly one Authorization header, whose value is the scheme Bearer, in
/// any letter case, one space and the secret of a live credential. It reads the store for every request, and remembers
/// nothing from one to the next (R12). A read that fails is a fault, and not a bad credential (R13).
/// </summary>
public sealed class CredentialCheck(ModuleContexts<ChannelsDbContext> contexts, ILogger<CredentialCheck> logger) : ICredentialCheck
{
    private const string Scheme = "Bearer";

    public async Task<Caller?> CallerOf(StringValues authorization, CancellationToken cancellationToken)
    {
        // A text of another form is no secret of the bank, and is answered with no read.
        if (!Secret.TryOf(PresentedIn(authorization), out var presented))
        {
            return null;
        }

        await using var context = contexts.Create();
        var row = await context.Credentials.AsNoTracking()
            .Where(row => row.CredentialId == presented.Id.Text)
            .Select(row => new { row.CorporateCustomerId, row.SecretHash, row.WithdrawnAt })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        if (!SecretHash.Of(row.SecretHash).Matches(presented.Hash))
        {
            logger.LogWarning("A request presented a wrong secret for the credential {CredentialId} of {CorporateCustomerId}.", presented.Id.Text, row.CorporateCustomerId);
            return null;
        }

        if (row.WithdrawnAt is not null)
        {
            logger.LogWarning("A request presented the credential {CredentialId} of {CorporateCustomerId}, which is withdrawn.", presented.Id.Text, row.CorporateCustomerId);
            return null;
        }

        return new Caller(row.CorporateCustomerId, presented.Id.Text);
    }

    /// <summary>The text after the scheme and one space, or null when the headers have another form.</summary>
    private static string? PresentedIn(StringValues authorization) =>
        authorization.Count == 1 && authorization[0] is { } value && value.StartsWith($"{Scheme} ", StringComparison.OrdinalIgnoreCase)
            ? value[(Scheme.Length + 1)..]
            : null;
}
