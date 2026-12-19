using System.Text.Json;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace MyBank.Architecture.Tests;

/// <summary>
/// Opens a project's assembly with its symbols, when they are beside it (SK4 R1). References are resolved, only
/// when a check needs it, from the folders of every assembly read, from the packages each project's restore
/// records, and from the shared frameworks: the base class library and those beside it (SK4 R2).
/// </summary>
public sealed class AssemblyReading : IDisposable
{
    private readonly DefaultAssemblyResolver _resolver = new();

    public AssemblyReading(IEnumerable<ProjectAssembly> assemblies, string root)
    {
        var projects = assemblies.ToList();
        var folders = projects.Select(assembly => Path.GetDirectoryName(assembly.AssemblyPath)!)
            .Concat(projects.SelectMany(assembly => PackageFolders(root, assembly)))
            .Append(SharedFrameworks.BaseClassLibraryFolder)
            .Concat(SharedFrameworks.OtherFolders())
            .Distinct(StringComparer.Ordinal);
        foreach (var folder in folders)
        {
            _resolver.AddSearchDirectory(folder);
        }
    }

    public ModuleDefinition Open(ProjectAssembly assembly)
    {
        var hasSymbols = File.Exists(Path.ChangeExtension(assembly.AssemblyPath, ".pdb"));
        return ModuleDefinition.ReadModule(assembly.AssemblyPath, new ReaderParameters
        {
            AssemblyResolver = _resolver,
            ReadSymbols = hasSymbols,
            SymbolReaderProvider = hasSymbols ? new PortablePdbReaderProvider() : null,
            InMemory = true,
        });
    }

    public void Dispose() => _resolver.Dispose();

    /// <summary>
    /// The folders that hold the assemblies of a project's packages, from the record its restore wrote
    /// (obj/project.assets.json): for each package, the folders of its compile and runtime assemblies, under each
    /// package folder where they are on disk.
    /// </summary>
    private static IEnumerable<string> PackageFolders(string root, ProjectAssembly project)
    {
        var assets = Path.Combine(root, Path.GetDirectoryName(project.File)!, "obj", "project.assets.json");
        if (!File.Exists(assets))
        {
            yield break;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(assets));
        var record = document.RootElement;
        var packageFolders = record.TryGetProperty("packageFolders", out var found)
            ? found.EnumerateObject().Select(folder => folder.Name).ToList()
            : [];
        if (!record.TryGetProperty("libraries", out var libraries) || !record.TryGetProperty("targets", out var targets))
        {
            yield break;
        }

        foreach (var target in targets.EnumerateObject())
        {
            foreach (var package in target.Value.EnumerateObject())
            {
                if (!libraries.TryGetProperty(package.Name, out var library)
                    || !library.TryGetProperty("path", out var libraryPath))
                {
                    continue;
                }

                var files = new[] { "compile", "runtime" }
                    .Where(kind => package.Value.TryGetProperty(kind, out _))
                    .SelectMany(kind => package.Value.GetProperty(kind).EnumerateObject().Select(file => file.Name))
                    .Where(file => file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
                foreach (var file in files)
                {
                    foreach (var packageFolder in packageFolders)
                    {
                        var folder = Path.GetDirectoryName(Path.Combine(packageFolder, libraryPath.GetString()!, file))!;
                        if (Directory.Exists(folder))
                        {
                            yield return folder;
                        }
                    }
                }
            }
        }
    }
}
