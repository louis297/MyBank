namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R3: the file of a data profile. It must not exist, its folder must, and it lies neither in a working tree of git nor
/// in the folder of an extract or of a package: it holds the balance of an account beside its account number.
/// </summary>
internal static class ProfileFile
{
    /// <summary>Why a data profile is not written into a file, or null when it may be.</summary>
    public static string? WhyNot(string file)
    {
        if (Path.Exists(file))
        {
            return $"{file} exists. A data profile goes into a new file.";
        }

        var folder = new DirectoryInfo(Path.GetDirectoryName(file)!);
        if (!folder.Exists)
        {
            return $"{file} cannot be made: the folder {folder.FullName} does not exist.";
        }

        return ExtractFolder.WorkingTreeAbove(folder) is { } tree ? $"{file} lies in a working tree of git ({tree}). A data profile holds the balances of accounts: put it outside."
            : ExtractFolder.ExtractAbove(folder) is { } extract ? $"{file} lies in the folder of an extract ({extract}). Nothing is written there: put it beside."
            : PackageFolder.Above(folder) is { } package ? $"{file} lies in the folder of a package ({package}). Nothing is written there: put it beside."
            : null;
    }

    /// <summary>Writes the file, for its owner alone. When that fails, no file is left.</summary>
    public static async Task Write(string file, byte[] bytes)
    {
        var stream = ExtractFolder.NewFile(file);
        try
        {
            await using (stream)
            {
                await stream.WriteAsync(bytes);
            }
        }
        catch
        {
            File.Delete(file);
            throw;
        }
    }
}
