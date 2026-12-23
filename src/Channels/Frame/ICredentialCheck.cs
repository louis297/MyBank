using Microsoft.Extensions.Primitives;

namespace MyBank.Channels.Frame;

/// <summary>Whose request it is: a corporate customer, by its id, and the credential that its system presented, by its id.</summary>
public sealed record Caller(string CorporateCustomerId, string CredentialId);

/// <summary>The one thing that the frame asks of what checks a credential (CH7 R36).</summary>
public interface ICredentialCheck
{
    /// <summary>The caller of a request with these Authorization headers, or null when it presented no good credential.</summary>
    Task<Caller?> CallerOf(StringValues authorization, CancellationToken cancellationToken);
}
