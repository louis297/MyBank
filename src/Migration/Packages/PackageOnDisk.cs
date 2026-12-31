using System.Security.Cryptography;

namespace MyBank.Migration.Packages;

/// <summary>
/// MG5 R5: the files of a package as they lie on the disk, held to the control file: the folder holds the six files and nothing else, and each of the five that
/// the control file names has the size and the SHA-256 that it gives. The bytes that were held are the bytes that are read: no file is opened twice.
/// </summary>
internal sealed class PackageOnDisk
{
    private readonly IReadOnlyDictionary<string, byte[]> _files;

    private PackageOnDisk(string name, ControlLine control, IReadOnlyDictionary<string, byte[]> files) => (Name, Control, _files) = (name, control, files);

    /// <summary>The name of the package: the SHA-256 of its control file.</summary>
    public string Name { get; }

    public ControlLine Control { get; }

    public byte[] BytesOf(string file) => _files[file];

    public static async Task<PackageOnDisk> Read(string folder, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(folder))
        {
            throw new PackageRefused($"There is no folder {folder}.");
        }

        string[] expected = [PackageFile.Control, .. PackageFile.Named];
        if (Array.Find(expected, file => !File.Exists(Path.Combine(folder, file))) is { } missing)
        {
            throw new PackageRefused($"{missing} is not there. A package is a folder with the files {string.Join(", ", expected)}.");
        }

        if (Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName).Except(expected).Order(StringComparer.Ordinal).FirstOrDefault() is { } more)
        {
            throw new PackageRefused($"{more} lies in the folder, and is no file of a package.");
        }

        var control = await File.ReadAllBytesAsync(Path.Combine(folder, PackageFile.Control), cancellationToken);
        var (line, named) = ControlFile.Read(TextLines.Of(PackageFile.Control, control));
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in named)
        {
            var bytes = await File.ReadAllBytesAsync(Path.Combine(folder, file.Name), cancellationToken);
            files[file.Name] = bytes.Length == file.Bytes && Sha256(bytes) == file.Sha256
                ? bytes
                : throw new PackageRefused($"{file.Name} has not the size and the SHA-256 that {PackageFile.Control} gives it: it was changed after it was packaged.");
        }

        return new PackageOnDisk(Sha256(control), line, files);
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
