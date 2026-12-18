namespace MyBank.Architecture.Tests;

/// <summary>
/// SK1 R6: a reference is declared in a project file and nowhere else. A shared build file holds no
/// ProjectReference, PackageReference or GlobalPackageReference; a project file under src/ holds no Import and
/// no Reference item. Every item counts, whatever condition it carries.
/// </summary>
public static class ReferenceDeclarationCheck
{
    private static readonly string[] ReferenceItems = ["ProjectReference", "PackageReference", "GlobalPackageReference"];

    public static IEnumerable<Failure> Run(RepositoryScan scan)
    {
        var inSharedBuildFiles =
            from file in scan.SharedBuildFiles
            from kind in ReferenceItems
            from element in file.Elements(kind)
            select new Failure(file.RelativePath, $"a {kind} item in a shared build file", Adr0001.Point(44));

        var inProjects =
            from file in scan.CSharpProjects(RepositoryScan.Src)
            from found in file.Elements("Import").Select(_ => "an Import")
                .Concat(file.Elements("Reference").Select(_ => "a Reference item"))
            select new Failure(file.RelativePath, $"{found} in a project file under src/", Adr0001.Point(44));

        return inSharedBuildFiles.Concat(inProjects);
    }
}
