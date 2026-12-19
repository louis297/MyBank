using System.Security.Cryptography;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG1 R29, R30: <c>backup &lt;folder&gt;</c>. Dumps both databases, each by pg_dump in its custom format inside the
/// database server's container, into a folder outside the repository, and writes the manifest last. Fineract may
/// be running, and is not stopped.
/// </summary>
public static class Backup
{
    public static async Task Run(ToolingContext context, string folder)
    {
        var target = Path.GetFullPath(folder);
        CheckFolder(context, target);

        var bank = new LegacyBank(context);
        var compose = bank.Compose;
        HashSet<string> present;
        try
        {
            present = await bank.ListDatabases();
        }
        catch (ToolingException exception)
        {
            throw new ToolingException($"The database server is not running, so there is nothing to back up. {exception.Message}");
        }

        var missing = LegacyBank.DatabaseNames.Where(name => !present.Contains(name)).ToList();
        if (missing.Count > 0)
        {
            throw new ToolingException($"The database server lacks {string.Join(" and ", missing)}, so there is no legacy bank to back up.");
        }

        var images = await Manifest.ImagesOf(compose);
        Directory.CreateDirectory(target);
        var dumps = new List<ManifestDump>();
        foreach (var database in LegacyBank.DatabaseNames)
        {
            var dump = await compose.Run(LegacyBank.Exec("pg_dump", "-U", "fineract", "-Fc", database));
            if (!dump.Succeeded)
            {
                throw new ToolingException($"pg_dump of {database} failed, so {target} is not a backup. Compose wrote: {dump.Error.Trim()}");
            }

            var file = database + ".dump";
            await File.WriteAllBytesAsync(Path.Combine(target, file), dump.Output);
            dumps.Add(new ManifestDump(database, file, dump.Output.LongLength, Convert.ToHexStringLower(SHA256.HashData(dump.Output))));
            await context.Output.WriteLineAsync($"Dumped {database} to {file} ({dump.Output.LongLength} bytes).");
        }

        var manifest = new Manifest(Manifest.CurrentForm, images, dumps);
        await File.WriteAllTextAsync(Path.Combine(target, Manifest.FileName), manifest.ToJson());
        await context.Output.WriteLineAsync($"Wrote the manifest {Manifest.FileName}: {target} is a backup.");
    }

    /// <summary>The folder must not exist or be empty, and must not lie inside the repository's working tree.</summary>
    private static void CheckFolder(ToolingContext context, string target)
    {
        var repository = Path.GetFullPath(Path.Combine(context.LegacyFolder, ".."));
        var relative = Path.GetRelativePath(repository, target);
        var outside = relative == ".."
            || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || Path.IsPathRooted(relative);
        if (!outside)
        {
            throw new ToolingException($"{target} lies inside the repository's working tree ({repository}). A backup holds secrets: put it outside.");
        }

        if (File.Exists(target) || (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any()))
        {
            throw new ToolingException($"{target} is not empty. A backup goes into a folder that does not exist yet, or is empty.");
        }
    }
}
