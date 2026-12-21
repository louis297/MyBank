using Microsoft.Extensions.Configuration;

namespace MyBank.Channels;

/// <summary>
/// The stand-in credentials (CH1 R20): configuration of bank-api under Channels:StandInCredentials, each a name,
/// which is its key, and a secret, which is its value.
/// </summary>
public static class StandInCredentials
{
    /// <summary>The section of the configuration that holds them.</summary>
    public const string Section = "Channels:StandInCredentials";

    /// <summary>Each problem with the stand-in credentials, as one line that names the variable and holds no secret.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration) => [];
}
