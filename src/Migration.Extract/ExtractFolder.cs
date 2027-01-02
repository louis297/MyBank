namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R27: the folder of an extract, which the verb makes. It must not exist yet or must be empty, and lies neither in a working
/// tree of git nor in the folder of another extract or of a package: an extract holds the name, the tax number and the balances of
/// every customer.
/// </summary>
internal static class ExtractFolder
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>Why an extract is not written into a folder, or null when it may be.</summary>
    public static string? WhyNot(string folder)
    {
        var at = new DirectoryInfo(folder);
        return WorkingTreeAbove(at) is { } tree ? $"{folder} lies in a working tree of git ({tree}). An extract holds the data of every customer: put it outside."
            : IsTaken(folder) ? $"{folder} is not empty, or is a file. An extract goes into a folder that does not exist yet, or is empty."
            : ExtractAbove(at) is { } extract ? $"{folder} lies in the folder of an extract ({extract}). Nothing is written there: put it beside."
            : PackageFolder.Above(at) is { } package ? $"{folder} lies in the folder of a package ({package}). Nothing is written there: put it beside."
            : null;
    }

    /// <summary>Whether something is where a folder is to be made: a file, or a folder that holds anything.</summary>
    public static bool IsTaken(string folder) => File.Exists(folder) || (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any());

    /// <summary>The working tree of git that a folder lies in, or null when it lies in none.</summary>
    public static string? WorkingTreeAbove(DirectoryInfo folder) => Above(folder, ".git");

    /// <summary>The folder of an extract that a folder is or lies in, or null when there is none.</summary>
    public static string? ExtractAbove(DirectoryInfo folder) => Above(folder, ExtractFiles.ManifestName);

    /// <summary>The folder, or the nearest above it, that holds an entry of a name, looked for behind a link too.</summary>
    public static string? Above(DirectoryInfo folder, string entry)
    {
        for (var at = folder; at is not null; at = at.Parent)
        {
            if (Path.Exists(Path.Combine(at.FullName, entry)))
            {
                return at.FullName;
            }

            if (at.Exists && at.ResolveLinkTarget(returnFinalTarget: true) is DirectoryInfo target && Above(target, entry) is { } behind)
            {
                return behind;
            }
        }

        return null;
    }

    /// <summary>
    /// Writes files into a folder, in the order in which they are given: what makes the folder whole comes last. The folder and each file are for their owner alone, on a system that
    /// has such permissions, also a folder that was there and was empty. No file that is there is written over.
    /// </summary>
    public static async Task Write(string folder, IEnumerable<WrittenFile> files)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            const UnixFileMode OfTheFolder = OwnerOnly | UnixFileMode.UserExecute;
            Directory.CreateDirectory(folder, OfTheFolder);
            File.SetUnixFileMode(folder, OfTheFolder);
        }

        foreach (var file in files)
        {
            await using var stream = NewFile(Path.Combine(folder, file.Name));
            await stream.WriteAsync(file.Bytes);
        }
    }

    /// <summary>Makes a file that is not there yet, for its owner alone on a system that has such permissions.</summary>
    public static FileStream NewFile(string file)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = OwnerOnly;
        }

        return new FileStream(file, options);
    }
}
