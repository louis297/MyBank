namespace MyBank.Migration.Extract;

/// <summary>
/// MG9 R3: the folder of a package, which the verb makes. It must not exist yet or must be empty, and lies neither in a working
/// tree of git nor in the folder of an extract or of another package: a package holds the name, the tax number and the balance of
/// every customer that is brought.
/// </summary>
internal static class PackageFolder
{
    /// <summary>Why a package is not written into a folder, or null when it may be.</summary>
    public static string? WhyNot(string folder)
    {
        var at = new DirectoryInfo(folder);
        return ExtractFolder.WorkingTreeAbove(at) is { } tree ? $"{folder} lies in a working tree of git ({tree}). A package holds the data of every customer: put it outside."
            : ExtractFolder.ExtractAbove(at) is { } extract ? $"{folder} lies in the folder of an extract ({extract}). Nothing is written there: put it beside."
            : Above(at) is { } package ? $"{folder} lies in the folder of a package ({package}). Nothing is written there: put it beside."
            : ExtractFolder.IsTaken(folder) ? $"{folder} is not empty, or is a file. A package goes into a folder that does not exist yet, or is empty."
            : null;
    }

    /// <summary>The folder of a package that a folder is or lies in, or null when there is none (R9).</summary>
    public static string? Above(DirectoryInfo folder) => ExtractFolder.Above(folder, PackageFile.Control);
}
