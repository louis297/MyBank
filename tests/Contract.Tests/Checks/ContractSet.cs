using System.Text.RegularExpressions;

namespace MyBank.Contract.Tests;

/// <summary>The folder docs/contracts under a root, read once for every check.</summary>
public sealed partial class ContractSet
{
    private ContractSet(string root, MarkdownFile? readme, IReadOnlyList<string> files, IReadOnlyList<string> folders, IReadOnlyList<VersionFolder> versions)
    {
        Root = root;
        Readme = readme;
        Files = files;
        Folders = folders;
        Versions = versions;
    }

    public string Root { get; }

    /// <summary>docs/contracts/README.md, or null when it is not there.</summary>
    public MarkdownFile? Readme { get; }

    /// <summary>The files directly in docs/contracts, as paths from the root.</summary>
    public IReadOnlyList<string> Files { get; }

    /// <summary>The folders directly in docs/contracts that are not the folder of a major version.</summary>
    public IReadOnlyList<string> Folders { get; }

    /// <summary>The folders of the major versions, v1 and the like, in the order of their numbers.</summary>
    public IReadOnlyList<VersionFolder> Versions { get; }

    public static ContractSet Load(string root)
    {
        var folder = Path.Combine(root, ContractPaths.Folder);
        var readmePath = Path.Combine(root, ContractPaths.Readme);
        var readme = File.Exists(readmePath) ? MarkdownFile.Read(root, ContractPaths.Readme) : null;

        var files = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder).Select(file => Relative(root, file)).Order(StringComparer.Ordinal).ToList()
            : [];
        var versions = new List<VersionFolder>();
        var others = new List<string>();
        if (Directory.Exists(folder))
        {
            foreach (var path in Directory.EnumerateDirectories(folder).Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileName(path);
                if (VersionFolderName().Match(name) is { Success: true } match)
                {
                    versions.Add(VersionFolder.Load(root, int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)));
                }
                else
                {
                    others.Add(Relative(root, path));
                }
            }
        }

        return new ContractSet(root, readme, files, others, [.. versions.OrderBy(version => version.Major)]);
    }

    public static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    [GeneratedRegex("^v([1-9][0-9]{0,5})$")]
    private static partial Regex VersionFolderName();
}

/// <summary>The folder of one major version: docs/contracts/v1.</summary>
public sealed class VersionFolder
{
    private VersionFolder(string root, int major, string path, IReadOnlyList<string> files, IReadOnlyList<string> folders, MarkdownFile? changelog, Description? description, Description? landed, bool hasExamples)
    {
        Root = root;
        Major = major;
        Path = path;
        Files = files;
        Folders = folders;
        Changelog = changelog;
        Description = description;
        Landed = landed;
        HasExamples = hasExamples;
    }

    /// <summary>The root that the paths are from.</summary>
    public string Root { get; }

    public int Major { get; }

    /// <summary>The path of the folder from the root.</summary>
    public string Path { get; }

    /// <summary>The files directly in the folder, as paths from the root.</summary>
    public IReadOnlyList<string> Files { get; }

    /// <summary>The folders directly in the folder, as paths from the root.</summary>
    public IReadOnlyList<string> Folders { get; }

    public MarkdownFile? Changelog { get; }

    public Description? Description { get; }

    /// <summary>The landed description (CH10 R35), or null when it is not there.</summary>
    public Description? Landed { get; }

    public bool HasExamples { get; }

    public static VersionFolder Load(string root, int major)
    {
        var path = ContractPaths.VersionFolder(major);
        var full = System.IO.Path.Combine(root, path);
        var files = Directory.EnumerateFiles(full).Select(file => ContractSet.Relative(root, file)).Order(StringComparer.Ordinal).ToList();
        var folders = Directory.EnumerateDirectories(full).Select(folder => ContractSet.Relative(root, folder)).Order(StringComparer.Ordinal).ToList();
        var changelog = files.Contains(ContractPaths.Changelog(major)) ? MarkdownFile.Read(root, ContractPaths.Changelog(major)) : null;
        var description = files.Contains(ContractPaths.Description(major)) ? Description.Read(root, ContractPaths.Description(major)) : null;
        var landed = files.Contains(ContractPaths.Landed(major)) ? Description.Read(root, ContractPaths.Landed(major)) : null;
        return new VersionFolder(root, major, path, files, folders, changelog, description, landed, folders.Contains(ContractPaths.Examples(major)));
    }
}
