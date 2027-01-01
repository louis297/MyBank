using System.Text;

namespace MyBank.Migration.Reconciling;

/// <summary>
/// MG5 R34 and MG8 R23: the file of a report: that of a reconciliation, or that of a parallel run. It must not exist, its folder must, and it lies neither in a working tree of git nor in the folder of an extract or of a
/// package: it holds the balance of an account beside its account number. The legacy side holds its own files to the same, and shares no code with this.
/// </summary>
internal static class ReportFile
{
    /// <summary>What no folder above the file may hold, and what such a folder is.</summary>
    private static readonly IReadOnlyList<(string Entry, string Folder)> NotIn = [(".git", "a working tree of git"), ("extract.json", "the folder of an extract"), ("control.json", "the folder of a package")];

    /// <summary>Why a report is not written into a file, or null when it may be.</summary>
    /// <param name="file">The file.</param>
    /// <param name="what">What it is to hold, such as "A reconciliation report", as a sentence begins with it.</param>
    public static string? WhyNot(string file, string what)
    {
        if (Path.Exists(file))
        {
            return $"{file} exists. {what} goes into a new file.";
        }

        var folder = new DirectoryInfo(Path.GetDirectoryName(file)!);
        return !folder.Exists
            ? $"{file} cannot be made: the folder {folder.FullName} does not exist."
            : NotIn
                .Select(its => (its.Folder, At: Above(folder, its.Entry)))
                .Where(its => its.At is not null)
                .Select(its => $"{file} lies in {its.Folder} ({its.At}). {what} holds the balances of accounts: put it elsewhere.")
                .FirstOrDefault();
    }

    /// <summary>Writes the lines into the file, for its owner alone on a system that has such permissions. When that fails, no file is left.</summary>
    public static async Task Write(string file, IEnumerable<string> lines)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        var stream = new FileStream(file, options);
        try
        {
            await using (stream)
            {
                await stream.WriteAsync(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(string.Concat(lines.Select(line => $"{line}\n"))));
            }
        }
        catch
        {
            File.Delete(file);
            throw;
        }
    }

    /// <summary>The folder, or the nearest above it, that holds an entry of a name, looked for behind a link too.</summary>
    private static string? Above(DirectoryInfo folder, string entry)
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
}
