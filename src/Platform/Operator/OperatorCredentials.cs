using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;

namespace MyBank.Platform.Operator;

/// <summary>
/// The operator credentials (CH2 R56, ADR 0007 points 15 to 21): configuration of bank-api under
/// <c>Operator:Credentials</c>, each a name, which is its key and the operator's name, and a secret, which is its
/// value. R56 gives the forms of both.
/// </summary>
public sealed partial class OperatorCredentials
{
    /// <summary>The section of the configuration that holds them.</summary>
    public const string Section = "Operator:Credentials";

    private const string Scheme = "Bearer";

    private readonly (string Name, byte[] Secret)[] _credentials;

    public OperatorCredentials(IConfiguration configuration) =>
        _credentials = [.. Read(configuration).Where(credential => credential.Secret.Length > 0).Select(credential => (credential.Name, Encoding.UTF8.GetBytes(credential.Secret)))];

    /// <summary>True when there is no operator credential at all.</summary>
    public bool NoneConfigured => _credentials.Length == 0;

    /// <summary>Each problem with the operator credentials, as one line that names the variable and holds no secret.</summary>
    /// <param name="configuration">The configuration of the host.</param>
    /// <param name="reserved">The names that the bank records for itself, which no operator has in any letter case.</param>
    public static IReadOnlyList<string> Check(IConfiguration configuration, params IReadOnlyList<string> reserved)
    {
        var problems = new List<string>();
        var credentials = Read(configuration);
        foreach (var (name, secret) in credentials)
        {
            if (!Name().IsMatch(name))
            {
                problems.Add($"{Variable(name)}: the name of an operator credential is 1 to 35 characters, each a letter, a digit or a hyphen.");
            }

            if (reserved.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                problems.Add($"{Variable(name)}: the bank records the name for itself, and no operator has it.");
            }

            if (!Secret().IsMatch(secret))
            {
                problems.Add($"{Variable(name)}: the secret of an operator credential is 32 to 128 characters, each a letter, a digit, or one of - . _ ~.");
            }
        }

        foreach (var shared in credentials.Where(credential => credential.Secret.Length > 0).GroupBy(credential => credential.Secret, StringComparer.Ordinal).Where(group => group.Count() > 1))
        {
            problems.Add($"{string.Join(" and ", shared.Select(credential => Variable(credential.Name)))}: two operator credentials have the same secret.");
        }

        return problems;
    }

    /// <summary>The name and the secret of each operator credential in the configuration.</summary>
    public static IReadOnlyList<(string Name, string Secret)> Read(IConfiguration configuration) =>
        [.. configuration.GetSection(Section).GetChildren().Select(child => (child.Key, child.Value ?? string.Empty))];

    /// <summary>The environment variable that holds the secret of the credential of the name.</summary>
    public static string Variable(string name) => $"{Section.Replace(":", "__", StringComparison.Ordinal)}__{name}";

    /// <summary>
    /// The operator's name when the request has a good operator credential: exactly one Authorization header, the scheme
    /// Bearer in any letter case, one space and the secret, compared in a time that does not depend on where two
    /// secrets differ. Otherwise null.
    /// </summary>
    public string? NameOf(StringValues authorization)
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

    [GeneratedRegex("^[A-Za-z0-9-]{1,35}$")]
    private static partial Regex Name();

    [GeneratedRegex("^[A-Za-z0-9._~-]{32,128}$")]
    private static partial Regex Secret();
}
