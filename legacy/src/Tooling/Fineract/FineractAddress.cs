using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>Where Fineract listens on this machine (LG1 R9).</summary>
public static class FineractAddress
{
    public static readonly Uri Origin = new($"http://127.0.0.1:{Compose.FineractPort.ToString(CultureInfo.InvariantCulture)}");

    /// <summary>The base address of the API.</summary>
    public static readonly Uri Api = new(Origin, "/fineract-provider/api/v1");

    /// <summary>The health route (LG1 R24), which asks for no credential.</summary>
    public static readonly Uri Health = new(Origin, "/fineract-provider/actuator/health");

    /// <summary>The one tenant of the legacy bank.</summary>
    public const string Tenant = "default";
}
