using Mono.Cecil;
using Mono.Cecil.Cil;

namespace MyBank.Architecture.Tests;

/// <summary>
/// Opens a project's assembly with its symbols, when they are beside it (SK4 R1). References are resolved from
/// the folders of every assembly read and from the base class library, only when a check needs it.
/// </summary>
public sealed class AssemblyReading : IDisposable
{
    private readonly DefaultAssemblyResolver _resolver = new();

    public AssemblyReading(IEnumerable<ProjectAssembly> assemblies)
    {
        foreach (var folder in assemblies.Select(assembly => Path.GetDirectoryName(assembly.AssemblyPath)!).Distinct())
        {
            _resolver.AddSearchDirectory(folder);
        }

        _resolver.AddSearchDirectory(CaseCompiler.BaseClassLibraryFolder);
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
}
