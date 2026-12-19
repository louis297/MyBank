using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling;

/// <summary>One dump a manifest names: its database, its file, its size in bytes and the SHA-256 of its bytes.</summary>
public sealed record ManifestDump(string Database, string File, long Bytes, string Sha256);

/// <summary>
/// LG1 R30: a backup's manifest, <c>backup.json</c>. It holds the number of its form, the two images as the
/// compose file names them, and the dumps. It holds no time, no password and no name of the machine.
/// </summary>
public sealed record Manifest(int Form, IReadOnlyDictionary<string, string> Images, IReadOnlyList<ManifestDump> Dumps)
{
    public const string FileName = "backup.json";
    public const int CurrentForm = 1;

    public static readonly string[] Services = ["db", "fineract"];

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public string ToJson()
    {
        var images = new JsonObject();
        foreach (var service in Services)
        {
            images[service] = Images[service];
        }

        var dumps = new JsonArray();
        foreach (var dump in Dumps)
        {
            dumps.Add(new JsonObject
            {
                ["database"] = dump.Database,
                ["file"] = dump.File,
                ["bytes"] = dump.Bytes,
                ["sha256"] = dump.Sha256,
            });
        }

        return new JsonObject { ["form"] = Form, ["images"] = images, ["dumps"] = dumps }.ToJsonString(Indented) + "\n";
    }

    /// <summary>The images the compose file names, by service, as Compose gives them.</summary>
    public static async Task<Dictionary<string, string>> ImagesOf(Compose compose)
    {
        var config = await compose.Require("Reading the compose file", "config", "--format", "json");
        var images = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using var document = JsonDocument.Parse(config.Output);
            var services = document.RootElement.GetProperty("services");
            foreach (var service in Services)
            {
                images[service] = services.GetProperty(service).GetProperty("image").GetString()
                    ?? throw new ToolingException($"The compose file names no image for {service}.");
            }
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new ToolingException("Compose did not give the images of the compose file.", exception);
        }

        return images;
    }
}
