using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;

namespace MyBank.Channels.Frame;

/// <summary>
/// Whether a request has a good credential (CH1 R19): exactly one Authorization header, whose value is the scheme
/// Bearer, in any letter case, one space and the secret of a stand-in credential. A secret is compared in a time
/// that does not depend on where two secrets differ.
/// </summary>
internal sealed class Credential(IConfiguration configuration)
{
    private const string Scheme = "Bearer";

    private readonly byte[][] _secrets =
        [.. StandInCredentials.Read(configuration).Where(credential => credential.Secret.Length > 0).Select(credential => Encoding.UTF8.GetBytes(credential.Secret))];

    /// <summary>True when there is no stand-in credential at all.</summary>
    public bool NoneConfigured => _secrets.Length == 0;

    public bool IsGood(StringValues authorization)
    {
        if (authorization.Count != 1 || authorization[0] is not { } value)
        {
            return false;
        }

        if (value.Length <= Scheme.Length || value[Scheme.Length] != ' ' ||
            !value.AsSpan(0, Scheme.Length).Equals(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var presented = Encoding.UTF8.GetBytes(value[(Scheme.Length + 1)..]);
        var good = false;
        foreach (var secret in _secrets)
        {
            good |= CryptographicOperations.FixedTimeEquals(presented, secret);
        }

        return good;
    }
}
