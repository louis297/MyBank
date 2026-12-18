namespace MyBank.Architecture.Tests;

/// <summary>SK1 R4, last sentence: no project file sets a target framework of its own.</summary>
public static class TargetFrameworkCheck
{
    private static readonly string[] Properties = ["TargetFramework", "TargetFrameworks"];

    public static IEnumerable<Failure> Run(RepositoryScan scan) =>
        from file in scan.CSharpProjects(RepositoryScan.Src, RepositoryScan.Tests)
        from property in Properties
        from element in file.Elements(property)
        select new Failure(file.RelativePath, $"a {property} of its own", Adr0001.Point(2));
}
