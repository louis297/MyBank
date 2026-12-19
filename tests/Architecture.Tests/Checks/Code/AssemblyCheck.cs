namespace MyBank.Architecture.Tests;

/// <summary>A project under src/ whose assembly is on disk: its file, its short name and its assembly.</summary>
public sealed record ProjectAssembly(string File, string ShortName, string AssemblyPath);

/// <summary>
/// SK4 R2: every project file under src/ has an assembly recorded by the build, and that assembly is on disk; and
/// every assembly a check needs to read can be found.
/// </summary>
public static class AssemblyCheck
{
    public static (IReadOnlyList<CodeFailure> Failures, IReadOnlyList<ProjectAssembly> Assemblies) Run(
        RepositoryScan scan, IReadOnlyDictionary<string, string> record)
    {
        var failures = new List<CodeFailure>();
        var assemblies = new List<ProjectAssembly>();

        foreach (var project in scan.CSharpProjects(RepositoryScan.Src))
        {
            if (!record.TryGetValue(project.RelativePath, out var assemblyPath))
            {
                failures.Add(new CodeFailure(
                    project.RelativePath, null, "no assembly is recorded for this project", Adr0001.Point(44)));
            }
            else if (!File.Exists(assemblyPath))
            {
                failures.Add(new CodeFailure(
                    project.RelativePath, null, $"its assembly {Path.GetFileName(assemblyPath)} is not on disk", Adr0001.Point(44)));
            }
            else
            {
                assemblies.Add(new ProjectAssembly(project.RelativePath, project.Segments[1], assemblyPath));
            }
        }

        return (failures, assemblies);
    }

    /// <summary>The failures for the assemblies a project's code needs a check to read and that cannot be found.</summary>
    public static IEnumerable<CodeFailure> Unresolved(ProjectAssembly project, ModuleCode code) =>
        code.Unresolved.Select(use => Unresolved(project, use.Owner, use.Assembly));

    /// <summary>An assembly that the code of <paramref name="owner"/> needs a check to read, and that cannot be found.</summary>
    public static CodeFailure Unresolved(ProjectAssembly project, Mono.Cecil.TypeDefinition owner, string assembly) =>
        new(project.File, TypeKinds.OwnerName(owner), $"the assembly {assembly}, which cannot be found", Adr0001.Point(44));
}
