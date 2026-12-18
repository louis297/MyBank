namespace MyBank.Architecture.Tests;

/// <summary>
/// SK1 R9: no project file or shared build file outside legacy/ names a path that leads into legacy/, and none
/// under legacy/ names a path that leads into src/ or tests/. A path is looked for in every attribute value and
/// in the text of every element with no child element; the value is split at ';' and each piece is read as a
/// path from the file's own folder. A piece built from an MSBuild property is not followed.
/// </summary>
public static class LegacyPathCheck
{
    public static IEnumerable<Failure> Run(RepositoryScan scan)
    {
        var legacy = scan.FolderAtRoot(RepositoryScan.Legacy);
        var forbiddenFromLegacy = new[] { RepositoryScan.Src, RepositoryScan.Tests };

        var files = scan.CSharpProjects(RepositoryScan.Src, RepositoryScan.Tests, RepositoryScan.Legacy)
            .Concat(scan.SharedBuildFiles);

        foreach (var file in files)
        {
            var inLegacy = file.Area == RepositoryScan.Legacy;

            foreach (var piece in Values(file).SelectMany(RepositoryPaths.SplitList))
            {
                if (piece.Contains("$(", StringComparison.Ordinal)
                    || RepositoryPaths.Resolve(file.Folder, piece) is not { } fullPath)
                {
                    continue;
                }

                if (!inLegacy && RepositoryPaths.IsWithin(fullPath, legacy))
                {
                    yield return new Failure(file.RelativePath, $"a path into legacy/: {piece}", Adr0001.Point(48));
                }

                if (inLegacy
                    && forbiddenFromLegacy.FirstOrDefault(area => RepositoryPaths.IsWithin(fullPath, scan.FolderAtRoot(area))) is { } target)
                {
                    yield return new Failure(file.RelativePath, $"a path from legacy/ into {target}/: {piece}", Adr0001.Point(48));
                }
            }
        }
    }

    /// <summary>Every attribute value, and the text of every element that has no child element.</summary>
    private static IEnumerable<string> Values(RepositoryFile file)
    {
        foreach (var element in file.Xml.Descendants())
        {
            foreach (var attribute in element.Attributes())
            {
                yield return attribute.Value;
            }

            if (!element.HasElements)
            {
                yield return element.Value;
            }
        }
    }
}
