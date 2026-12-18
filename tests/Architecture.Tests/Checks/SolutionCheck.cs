using System.Xml.Linq;

namespace MyBank.Architecture.Tests;

/// <summary>SK1 R1: MyBank.slnx at the root lists every project file under src/ and tests/, and nothing else.</summary>
public static class SolutionCheck
{
    public static IEnumerable<Failure> Run(RepositoryScan scan)
    {
        var solutionPath = Path.Combine(scan.Root, RepositoryRoot.SolutionFileName);
        if (!File.Exists(solutionPath))
        {
            yield return new Failure(RepositoryRoot.SolutionFileName, "no solution at the root", Adr0001.Point(3));
            yield break;
        }

        var projects = scan.CSharpProjects(RepositoryScan.Src, RepositoryScan.Tests)
            .ToDictionary(file => file.FullPath, StringComparer.Ordinal);

        var listed = XDocument.Load(solutionPath).Descendants()
            .Where(element => element.Name.LocalName == "Project")
            .Select(element => (string?)element.Attribute("Path"))
            .OfType<string>()
            .ToList();

        var listedFullPaths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in listed)
        {
            var fullPath = RepositoryPaths.Resolve(scan.Root, entry);
            if (fullPath is not null && projects.ContainsKey(fullPath))
            {
                listedFullPaths.Add(fullPath);
                continue;
            }

            var shown = entry.Replace('\\', '/');
            if (fullPath is not null && RepositoryPaths.IsWithin(fullPath, scan.FolderAtRoot(RepositoryScan.Legacy)))
            {
                yield return new Failure(RepositoryRoot.SolutionFileName, $"lists {shown}, which is under legacy/", Adr0001.Point(47));
            }
            else
            {
                yield return new Failure(
                    RepositoryRoot.SolutionFileName,
                    $"lists {shown}, which is not a project file under src/ or tests/",
                    Adr0001.Point(3));
            }
        }

        foreach (var project in projects.Values.Where(project => !listedFullPaths.Contains(project.FullPath)))
        {
            yield return new Failure(project.RelativePath, "a project file that MyBank.slnx does not list", Adr0001.Point(3));
        }
    }
}
