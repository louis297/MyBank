using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;

namespace MyBank.Platform.Operator;

/// <summary>
/// The operator credentials (CH2 R56, ADR 0007 points 15 to 21): configuration of bank-api under
/// <c>Operator:Credentials</c>, each a name, which is its key and the operator's name, and a secret, which is its
/// value. The name and the secret have the forms of CH1 R20.
/// </summary>
public sealed class OperatorCredentials
{
    /// <summary>The section of the configuration that holds them.</summary>
    public const string Section = "Operator:Credentials";

    public OperatorCredentials(IConfiguration configuration) => throw new NotImplementedException();

    /// <summary>True when there is no operator credential at all.</summary>
    public bool NoneConfigured => throw new NotImplementedException();

    /// <summary>Each problem with the operator credentials, as one line that names the variable and holds no secret.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration) => throw new NotImplementedException();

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
    public string? NameOf(StringValues authorization) => throw new NotImplementedException();
}
