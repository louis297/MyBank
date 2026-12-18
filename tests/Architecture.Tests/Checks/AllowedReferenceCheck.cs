namespace MyBank.Architecture.Tests;

/// <summary>
/// SK1 R7: every ProjectReference in a project under src/ points to a project that the table of ADR 0001 point 5
/// allows for it. A project is known by the folder it sits in directly under src/. A path built from an MSBuild
/// property is not followed.
/// </summary>
public static class AllowedReferenceCheck
{
    public static IEnumerable<Failure> Run(RepositoryScan scan)
    {
        foreach (var file in scan.CSharpProjects(RepositoryScan.Src))
        {
            var from = ShortName(file.Segments) ?? file.RelativePath;
            var row = ModuleTable.Find(from);

            foreach (var element in file.Elements("ProjectReference"))
            {
                foreach (var piece in RepositoryPaths.SplitList((string?)element.Attribute("Include") ?? string.Empty))
                {
                    if (Check(scan, file, from, row, piece) is { } failure)
                    {
                        yield return failure;
                    }
                }
            }
        }
    }

    private static Failure? Check(RepositoryScan scan, RepositoryFile file, string from, ModuleRow? row, string piece)
    {
        if (piece.Contains("$(", StringComparison.Ordinal))
        {
            return null;
        }

        var fullPath = RepositoryPaths.Resolve(file.Folder, piece);
        var target = fullPath is null ? piece : RepositoryPaths.Relative(scan.Root, fullPath);

        if (fullPath is null || !File.Exists(fullPath))
        {
            return new Failure(file.RelativePath, $"a reference to {target}, which does not exist", Adr0001.Point(5));
        }

        if (RepositoryPaths.IsWithin(fullPath, scan.FolderAtRoot(RepositoryScan.Tests)))
        {
            return new Failure(file.RelativePath, $"a reference from {from} to {target}, a project under tests/", Adr0001.Point(46));
        }

        var to = ShortName(target.Split('/'));
        if (to is null || ModuleTable.Find(to) is null)
        {
            return new Failure(
                file.RelativePath,
                $"a reference from {from} to {target}, which is not a project of the table",
                Adr0001.Point(5));
        }

        return row is not null && row.MayReference.Contains(to, StringComparer.Ordinal)
            ? null
            : new Failure(file.RelativePath, $"a reference from {from} to {to}", Adr0001.Point(5));
    }

    /// <summary>The short name of a project file directly in a folder under src/: the name of that folder.</summary>
    private static string? ShortName(IReadOnlyList<string> segments) =>
        segments.Count == 3 && segments[0] == RepositoryScan.Src ? segments[1] : null;
}
