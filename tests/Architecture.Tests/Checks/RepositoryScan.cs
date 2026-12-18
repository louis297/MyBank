using System.Xml.Linq;

namespace MyBank.Architecture.Tests;

/// <summary>
/// The files the checks read: every project file under src/, tests/ and legacy/, and every shared build file
/// at the root or under those folders. Folders named bin and obj are never searched.
/// </summary>
public sealed class RepositoryScan
{
    public const string Src = "src";
    public const string Tests = "tests";
    public const string Legacy = "legacy";

    private static readonly string[] Areas = [Src, Tests, Legacy];
    private static readonly string[] ProjectExtensions = [".csproj", ".fsproj", ".vbproj"];
    private static readonly string[] SharedBuildFileNames =
        ["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props"];
    private static readonly string[] SkippedFolders = ["bin", "obj"];

    private RepositoryScan(string root, IReadOnlyList<RepositoryFile> projectFiles, IReadOnlyList<RepositoryFile> sharedBuildFiles)
    {
        Root = root;
        ProjectFiles = projectFiles;
        SharedBuildFiles = sharedBuildFiles;
    }

    /// <summary>The repository root, as a full path with no trailing separator.</summary>
    public string Root { get; }

    /// <summary>Every project file, of any language, under src/, tests/ and legacy/.</summary>
    public IReadOnlyList<RepositoryFile> ProjectFiles { get; }

    /// <summary>Every shared build file at the root and under src/, tests/ and legacy/.</summary>
    public IReadOnlyList<RepositoryFile> SharedBuildFiles { get; }

    /// <summary>The .csproj files under the given areas.</summary>
    public IEnumerable<RepositoryFile> CSharpProjects(params string[] areas) =>
        ProjectFiles.Where(file => file.IsCSharpProject && areas.Contains(file.Area));

    /// <summary>The full path of a folder directly under the root.</summary>
    public string FolderAtRoot(string name) => Path.Combine(Root, name);

    public static RepositoryScan Read(string root)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

        var underAreas = Areas
            .Select(area => Path.Combine(root, area))
            .Where(Directory.Exists)
            .SelectMany(FilesBelow)
            .ToList();

        var projectFiles = underAreas
            .Where(path => ProjectExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            .Select(path => new RepositoryFile(root, path))
            .ToList();

        var sharedBuildFiles = Directory.EnumerateFiles(root)
            .Concat(underAreas)
            .Where(path => SharedBuildFileNames.Contains(Path.GetFileName(path), StringComparer.Ordinal))
            .Select(path => new RepositoryFile(root, path))
            .ToList();

        return new RepositoryScan(root, projectFiles, sharedBuildFiles);
    }

    private static IEnumerable<string> FilesBelow(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            yield return file;
        }

        foreach (var child in Directory.EnumerateDirectories(folder))
        {
            if (SkippedFolders.Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var file in FilesBelow(child))
            {
                yield return file;
            }
        }
    }
}

/// <summary>One file of the repository, read as XML without evaluating it.</summary>
public sealed class RepositoryFile
{
    private XDocument? _xml;

    public RepositoryFile(string root, string fullPath)
    {
        FullPath = fullPath;
        RelativePath = RepositoryPaths.Relative(root, fullPath);
        Segments = RelativePath.Split('/');
        Folder = Path.GetDirectoryName(fullPath)!;
    }

    public string FullPath { get; }

    /// <summary>The path from the repository root, written with '/'.</summary>
    public string RelativePath { get; }

    public IReadOnlyList<string> Segments { get; }

    /// <summary>The full path of the folder that holds the file.</summary>
    public string Folder { get; }

    public string FileName => Segments[^1];

    /// <summary>src, tests or legacy for a file under one of them; empty for a file at the root.</summary>
    public string Area => Segments.Count > 1 ? Segments[0] : string.Empty;

    public bool IsCSharpProject => string.Equals(Path.GetExtension(FullPath), ".csproj", StringComparison.OrdinalIgnoreCase);

    public XDocument Xml => _xml ??= XDocument.Load(FullPath);

    /// <summary>
    /// Every element with the given local name, wherever it is in the file. A condition on the element or on
    /// a group around it does not hide it (SK1 R6).
    /// </summary>
    public IEnumerable<XElement> Elements(string localName) =>
        Xml.Descendants().Where(element => element.Name.LocalName == localName);
}

public static class RepositoryPaths
{
    /// <summary>A path from <paramref name="root"/>, written with '/'.</summary>
    public static string Relative(string root, string fullPath) =>
        Path.GetRelativePath(root, fullPath).Replace('\\', '/');

    /// <summary>Whether <paramref name="fullPath"/> is <paramref name="folder"/> or lies below it.</summary>
    public static bool IsWithin(string fullPath, string folder) =>
        string.Equals(fullPath, folder, StringComparison.Ordinal)
        || fullPath.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    /// <summary>Splits an MSBuild list at ';' and drops empty pieces.</summary>
    public static IEnumerable<string> SplitList(string value) =>
        value.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Reads a piece of a file as a path from <paramref name="folder"/>, with '/' and '\' both as separators.</summary>
    public static string? Resolve(string folder, string piece)
    {
        var normalized = piece.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar);
        try
        {
            return Path.GetFullPath(Path.Combine(folder, normalized));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
