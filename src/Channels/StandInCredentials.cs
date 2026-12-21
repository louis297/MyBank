using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using MyBank.Platform.Operator;

namespace MyBank.Channels;

/// <summary>
/// The stand-in credentials (CH1 R20): configuration of bank-api under Channels:StandInCredentials, each a name,
/// which is its key, and a secret, which is its value.
/// </summary>
public static partial class StandInCredentials
{
    /// <summary>The section of the configuration that holds them.</summary>
    public const string Section = "Channels:StandInCredentials";

    /// <summary>Each problem with the stand-in credentials, as one line that names the variable and holds no secret.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration)
    {
        var problems = new List<string>();
        var credentials = Read(configuration);
        foreach (var (name, secret) in credentials)
        {
            if (!Name().IsMatch(name))
            {
                problems.Add($"{Variable(name)}: the name of a stand-in credential is 1 to 35 characters, each a letter, a digit or a hyphen.");
            }

            if (!Secret().IsMatch(secret))
            {
                problems.Add($"{Variable(name)}: the secret of a stand-in credential is 32 to 128 characters, each a letter, a digit, or one of - . _ ~.");
            }
        }

        foreach (var shared in credentials.Where(credential => credential.Secret.Length > 0).GroupBy(credential => credential.Secret, StringComparer.Ordinal).Where(group => group.Count() > 1))
        {
            problems.Add($"{string.Join(" and ", shared.Select(credential => Variable(credential.Name)))}: two stand-in credentials have the same secret.");
        }

        // CH2 R56: one secret in both sets is a configuration that is wrong (ADR 0007 point 17).
        var operatorSecrets = OperatorCredentials.Read(configuration).Where(credential => credential.Secret.Length > 0).ToList();
        foreach (var (name, secret) in credentials.Where(credential => credential.Secret.Length > 0))
        {
            foreach (var operatorCredential in operatorSecrets.Where(credential => string.Equals(credential.Secret, secret, StringComparison.Ordinal)))
            {
                problems.Add($"{Variable(name)} and {OperatorCredentials.Variable(operatorCredential.Name)}: a stand-in credential and an operator credential have the same secret.");
            }
        }

        return problems;
    }

    /// <summary>The name and the secret of each stand-in credential in the configuration.</summary>
    internal static IReadOnlyList<(string Name, string Secret)> Read(IConfiguration configuration) =>
        [.. configuration.GetSection(Section).GetChildren().Select(child => (child.Key, child.Value ?? string.Empty))];

    /// <summary>The environment variable that holds a credential's secret.</summary>
    private static string Variable(string name) => $"{Section.Replace(":", "__", StringComparison.Ordinal)}__{name}";

    [GeneratedRegex("^[A-Za-z0-9-]{1,35}$")]
    private static partial Regex Name();

    [GeneratedRegex("^[A-Za-z0-9._~-]{32,128}$")]
    private static partial Regex Secret();
}
