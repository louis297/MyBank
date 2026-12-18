namespace MyBank.Architecture.Tests;

/// <summary>
/// SK1 R2: a project under src/ is src/&lt;short name&gt;/MyBank.&lt;short name&gt;.csproj with a short name from the
/// table; a project under tests/ is tests/&lt;name&gt;/MyBank.&lt;name&gt;.csproj; no project of another language.
/// One failure per file, for the first thing wrong with it.
/// </summary>
public static class ProjectLayoutCheck
{
    public static IEnumerable<Failure> Run(RepositoryScan scan)
    {
        var files = scan.ProjectFiles.Where(file => file.Area is RepositoryScan.Src or RepositoryScan.Tests);
        foreach (var file in files)
        {
            if (Check(file) is { } failure)
            {
                yield return failure;
            }
        }
    }

    private static Failure? Check(RepositoryFile file)
    {
        var point = Adr0001.Point(file.Area == RepositoryScan.Src ? 3 : 46);

        if (!file.IsCSharpProject)
        {
            return new Failure(file.RelativePath, "a project file in a language other than C#", Adr0001.Point(2));
        }

        if (file.Segments.Count != 3)
        {
            return new Failure(
                file.RelativePath,
                $"a project file that is not in a folder of its own directly under {file.Area}/",
                point);
        }

        var folder = file.Segments[1];
        var expected = $"MyBank.{folder}.csproj";
        if (!string.Equals(file.FileName, expected, StringComparison.Ordinal))
        {
            return File.Exists(Path.Combine(file.Folder, expected))
                ? new Failure(file.RelativePath, $"a second project file in {file.Area}/{folder}/", point)
                : new Failure(file.RelativePath, $"a project file that is not named {expected} after its folder", point);
        }

        if (file.Area == RepositoryScan.Src && ModuleTable.Find(folder) is null)
        {
            return new Failure(file.RelativePath, $"a project named {folder}, which is not in the table", Adr0001.Point(44));
        }

        return null;
    }
}
