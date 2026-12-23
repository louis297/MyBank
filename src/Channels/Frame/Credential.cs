using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;

namespace MyBank.Channels.Frame;

/// <summary>
/// Whether a request has a good credential (CH1 R19), and whose it is (CH3 R11): exactly one Authorization header, whose
/// value is the scheme Bearer, in any letter case, one space and the secret of a stand-in credential. A secret is
/// compared in a time that does not depend on where two secrets differ.
/// </summary>
public sealed class Credential(IConfiguration configuration) : ICredentialCheck
{
    private const string Scheme = "Bearer";

    private readonly (string Name, byte[] Secret)[] _credentials =
        [.. StandInCredentials.Read(configuration).Where(credential => credential.Secret.Length > 0).Select(credential => (credential.Name, Encoding.UTF8.GetBytes(credential.Secret)))];

    /// <summary>True when there is no stand-in credential at all.</summary>
    public bool NoneConfigured => _credentials.Length == 0;

    public Task<Caller?> CallerOf(StringValues authorization, CancellationToken cancellationToken) =>
        Task.FromResult(NameOf(authorization) is { } name ? new Caller(name, name) : null);

    /// <summary>The name of the credential that the request presented, or null when it presented no good one.</summary>
    private string? NameOf(StringValues authorization)
    {
        if (authorization.Count != 1 || authorization[0] is not { } value)
        {
            return null;
        }

        if (value.Length <= Scheme.Length || value[Scheme.Length] != ' ' ||
            !value.AsSpan(0, Scheme.Length).Equals(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var presented = Encoding.UTF8.GetBytes(value[(Scheme.Length + 1)..]);
        string? name = null;
        foreach (var credential in _credentials)
        {
            if (CryptographicOperations.FixedTimeEquals(presented, credential.Secret))
            {
                name = credential.Name;
            }
        }

        return name;
    }
}
