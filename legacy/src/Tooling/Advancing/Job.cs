using System.Text.Json;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG4 R1, R2, R8, R11: one of the scheduled jobs Fineract's image brings, as <c>GET /jobs</c> lists it: its
/// <c>shortName</c>, its name, whether it is on, whether it is running, and the version, status and error message of
/// its latest run, when it has one. A job with no run has no version.
/// </summary>
public sealed record Job(string ShortName, string Name, bool Active, bool Running, long? Version, string? Status, string? ErrorMessage)
{
    /// <summary>R2: the one job the bank uses, "Update Accounting Running Balances".</summary>
    public const string Used = "ACC_RBAL";

    /// <summary>R11: the status of a run that ended well.</summary>
    public const string Success = "success";

    /// <summary>Whether its latest run is a later one than the run of <paramref name="version"/>, or is there when that is none.</summary>
    public bool HasRunAfter(long? version) => Version is { } latest && (version is not { } earlier || latest > earlier);

    public static Job Read(JsonElement element)
    {
        var run = Json.Property(element, "lastRunHistory");
        return new Job(
            Json.Text(element, "shortName") ?? string.Empty,
            Json.Text(element, "displayName") ?? string.Empty,
            Json.Bool(element, "active") == true,
            Json.Bool(element, "currentlyRunning") == true,
            Json.Long(run, "version"),
            Json.Text(run, "status"),
            Json.Text(run, "jobRunErrorMessage"));
    }

    /// <summary>The jobs of <c>GET /jobs</c>, in the order of Fineract's list.</summary>
    public static IReadOnlyList<Job> List(JsonElement list) =>
        list.ValueKind == JsonValueKind.Array ? [.. list.EnumerateArray().Select(Read)] : [];
}
