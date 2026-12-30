namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R27: the folder of an extract, which the verb makes. It must not exist yet or must be empty, and must not lie in a
/// working tree of git: an extract holds the name, the tax number and the balances of every customer.
/// </summary>
internal static class ExtractFolder
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>Why an extract is not written into a folder, or null when it may be.</summary>
    public static string? WhyNot(string folder)
    {
        if (WorkingTreeAbove(new DirectoryInfo(folder)) is { } tree)
        {
            return $"{folder} lies in a working tree of git ({tree}). An extract holds the data of every customer: put it outside.";
        }

        return File.Exists(folder) || (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            ? $"{folder} is not empty, or is a file. An extract goes into a folder that does not exist yet, or is empty."
            : null;
    }

    /// <summary>The folder, or the nearest above it, that holds an entry <c>.git</c>, looked for behind a link too.</summary>
    private static string? WorkingTreeAbove(DirectoryInfo folder)
    {
        for (var at = folder; at is not null; at = at.Parent)
        {
            if (Path.Exists(Path.Combine(at.FullName, ".git")))
            {
                return at.FullName;
            }

            if (at.Exists && at.ResolveLinkTarget(returnFinalTarget: true) is DirectoryInfo target && WorkingTreeAbove(target) is { } behind)
            {
                return behind;
            }
        }

        return null;
    }

    /// <summary>
    /// Writes the data files and, last, the manifest. The folder
    /// that it makes and each file are for their owner alone, on a system that has such permissions. No file that is there
    /// is written over.
    /// </summary>
    public static async Task Write(string folder, ExtractFiles files)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            Directory.CreateDirectory(folder, OwnerOnly | UnixFileMode.UserExecute);
        }

        foreach (var file in files.Data.Append(files.Manifest))
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = OwnerOnly;
            }

            await using var stream = new FileStream(Path.Combine(folder, file.Name), options);
            await stream.WriteAsync(file.Bytes);
        }
    }
}
