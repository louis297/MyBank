using System.Security.Cryptography;
using System.Text.Json;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG1 R31: <c>restore &lt;folder&gt;</c>. Checks the folder first, reporting every problem, and changes nothing until
/// the check has passed. Then stops Fineract, brings the database server up, drops, creates and loads each database,
/// and goes on as <c>start</c> does.
/// </summary>
public static class Restore
{
    public static async Task Run(ToolingContext context, string folder)
    {
        var source = Path.GetFullPath(folder);
        var bank = new LegacyBank(context);
        var problems = await Check(source, bank.Compose);
        if (problems.Count > 0)
        {
            throw new ToolingException(
                $"{source} is not a backup that can be restored here. Nothing was changed." +
                string.Concat(problems.Select(problem => Environment.NewLine + "- " + problem)));
        }

        bank.MakePasswords();
        var compose = bank.Compose;
        await compose.Require("Stopping Fineract", "stop", "fineract");
        await context.Output.WriteLineAsync("Stopped Fineract.");
        await bank.StartDatabaseServer(createDatabases: false);
        foreach (var database in LegacyBank.DatabaseNames)
        {
            var dump = await File.ReadAllBytesAsync(Path.Combine(source, database + ".dump"));
            await NotABankUnless(compose, $"Dropping {database}", LegacyBank.Exec("dropdb", "-U", "fineract", "--if-exists", "--force", database));
            await NotABankUnless(compose, $"Creating {database}", LegacyBank.Exec("createdb", "-U", "fineract", "-O", "fineract", database));
            await NotABankUnless(compose, $"Loading {database}", LegacyBank.Exec("pg_restore", "-U", "fineract", "-d", database, "--exit-on-error"), dump);
            await context.Output.WriteLineAsync($"Put {database} back from {database}.dump.");
        }

        await bank.StartFineract();
        await bank.EnsureCredential();
        await context.Output.WriteLineAsync(FineractAddress.Api.AbsoluteUri);
    }

    private static async Task NotABankUnless(Compose compose, string what, string[] arguments, byte[]? input = null)
    {
        var result = await compose.Run(arguments, input);
        if (!result.Succeeded)
        {
            throw new ToolingException(
                $"{what} failed, so the two databases are not a bank now. Run restore again, or remove. Compose wrote: {result.Error.Trim()}");
        }
    }

    /// <summary>Every problem with the folder: the manifest, the dumps it names, and the images it was made with.</summary>
    private static async Task<List<string>> Check(string source, Compose compose)
    {
        var problems = new List<string>();
        var path = Path.Combine(source, Manifest.FileName);
        if (!File.Exists(path))
        {
            problems.Add($"There is no manifest {Manifest.FileName}.");
            return problems;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(await File.ReadAllBytesAsync(path));
        }
        catch (JsonException)
        {
            problems.Add($"The manifest {Manifest.FileName} cannot be read as JSON.");
            return problems;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("form", out var form)
                || form.ValueKind != JsonValueKind.Number
                || !form.TryGetInt32(out var number))
            {
                problems.Add($"The manifest {Manifest.FileName} has no form.");
                return problems;
            }

            if (number != Manifest.CurrentForm)
            {
                problems.Add($"The manifest is of form {number}; this tooling restores form {Manifest.CurrentForm}.");
                return problems;
            }

            CheckDumps(source, root, problems);
            await CheckImages(root, compose, problems);
        }

        return problems;
    }

    private static void CheckDumps(string source, JsonElement root, List<string> problems)
    {
        var dumps = root.TryGetProperty("dumps", out var array) && array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray().ToList()
            : [];
        var named = dumps.Select(dump => Text(dump, "database")).ToList();
        foreach (var missing in LegacyBank.DatabaseNames.Where(name => !named.Contains(name)))
        {
            problems.Add($"The manifest names no dump of {missing}.");
        }

        foreach (var extra in named.Where(name => !LegacyBank.DatabaseNames.Contains(name)))
        {
            problems.Add($"The manifest names a dump of {extra ?? "no database"}, which is not one of the two databases.");
        }

        foreach (var repeated in LegacyBank.DatabaseNames.Where(name => named.Count(given => given == name) > 1))
        {
            problems.Add($"The manifest names more than one dump of {repeated}.");
        }

        foreach (var dump in dumps.Where(dump => LegacyBank.DatabaseNames.Contains(Text(dump, "database"))))
        {
            var file = $"{Text(dump, "database")}.dump";
            var path = Path.Combine(source, file);
            if (Text(dump, "file") != file)
            {
                problems.Add($"The manifest names the file {Text(dump, "file")} for {Text(dump, "database")}, not {file}.");
            }
            else if (!File.Exists(path))
            {
                problems.Add($"The dump {file} is missing.");
            }
            else
            {
                var bytes = File.ReadAllBytes(path);
                var size = dump.TryGetProperty("bytes", out var value) && value.TryGetInt64(out var given) ? given : -1;
                if (bytes.LongLength != size)
                {
                    problems.Add($"The dump {file} has {bytes.LongLength} bytes; the manifest says {size}.");
                }
                else if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), Text(dump, "sha256"), StringComparison.Ordinal))
                {
                    problems.Add($"The dump {file} does not have the SHA-256 the manifest gives.");
                }
            }
        }
    }

    private static async Task CheckImages(JsonElement root, Compose compose, List<string> problems)
    {
        var current = await Manifest.ImagesOf(compose);
        var images = root.TryGetProperty("images", out var value) && value.ValueKind == JsonValueKind.Object ? value : default;
        foreach (var service in Manifest.Services)
        {
            var made = images.ValueKind == JsonValueKind.Object ? Text(images, service) : null;
            if (made != current[service])
            {
                problems.Add(
                    $"The backup was made with the {service} image {made ?? "(none)"}; the compose file names {current[service]}. " +
                    "A backup is restored on the images it was made with.");
            }
        }
    }

    private static string? Text(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
