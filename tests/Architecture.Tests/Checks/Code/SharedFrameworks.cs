namespace MyBank.Architecture.Tests;

/// <summary>
/// The shared frameworks of the .NET release this test runs on (SK4 R2): the base class library, and beside it the
/// others the SDK installed, such as ASP.NET Core, each at the version that goes with the base class library.
/// </summary>
public static class SharedFrameworks
{
    /// <summary>The folder of the shared framework Microsoft.NETCore.App that this test runs on.</summary>
    public static string BaseClassLibraryFolder => Path.GetDirectoryName(typeof(object).Assembly.Location)!;

    /// <summary>
    /// The folder of each shared framework other than the base class library: the same version as the base class
    /// library when it is installed, or else the latest of the same major version.
    /// </summary>
    public static IReadOnlyList<string> OtherFolders()
    {
        var baseLibrary = new DirectoryInfo(BaseClassLibraryFolder);
        var version = Version.Parse(baseLibrary.Name);
        var shared = baseLibrary.Parent!.Parent!;

        return shared.EnumerateDirectories()
            .Where(framework => framework.FullName != baseLibrary.Parent.FullName)
            .Select(framework => framework.EnumerateDirectories()
                .Select(folder => (folder, version: Version.TryParse(folder.Name, out var found) ? found : null))
                .Where(pair => pair.version is not null && pair.version.Major == version.Major)
                .OrderByDescending(pair => pair.version == version)
                .ThenByDescending(pair => pair.version)
                .Select(pair => pair.folder.FullName)
                .FirstOrDefault())
            .OfType<string>()
            .ToList();
    }

    /// <summary>The folder of one shared framework other than the base class library, by its name.</summary>
    public static string Folder(string name) =>
        OtherFolders().Single(folder => Path.GetFileName(Path.GetDirectoryName(folder)) == name);
}
