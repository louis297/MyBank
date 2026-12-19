using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace MyBank.Architecture.Tests;

/// <summary>One source file of a case: its full path on disk (it need not exist) and its text.</summary>
public sealed record CaseSource(string FullPath, string Text);

/// <summary>
/// Compiles the source files of a case into an assembly, with its symbols beside it, against the base class
/// library and the assemblies it is given (SK4, "Cases"). Nullable reference types are on, as in every project.
/// </summary>
public static class CaseCompiler
{
    private static readonly Lazy<IReadOnlyList<MetadataReference>> BaseClassLibrary = new(ReadBaseClassLibrary);

    /// <summary>The folder of the shared framework Microsoft.NETCore.App that this test runs on.</summary>
    public static string BaseClassLibraryFolder => SharedFrameworks.BaseClassLibraryFolder;

    /// <summary>
    /// Compiles <paramref name="sources"/> into <c>&lt;assemblyName&gt;.dll</c> in <paramref name="folder"/>, with
    /// <c>&lt;assemblyName&gt;.pdb</c> beside it unless <paramref name="withSymbols"/> is false. Returns the
    /// assembly's full path. A compile error throws.
    /// </summary>
    public static string Compile(
        string assemblyName,
        IEnumerable<CaseSource> sources,
        IEnumerable<string> references,
        string folder,
        bool withSymbols = true)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
        var trees = sources
            .Select(source => CSharpSyntaxTree.ParseText(source.Text, parseOptions, source.FullPath, System.Text.Encoding.UTF8))
            .ToList();

        var compilation = CSharpCompilation.Create(
            assemblyName,
            trees,
            [.. BaseClassLibrary.Value, .. references.Select(path => MetadataReference.CreateFromFile(path))],
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable,
                optimizationLevel: OptimizationLevel.Debug,
                deterministic: true));

        Directory.CreateDirectory(folder);
        var assemblyPath = Path.Combine(folder, assemblyName + ".dll");
        var symbolsPath = Path.Combine(folder, assemblyName + ".pdb");

        using var assembly = new MemoryStream();
        using var symbols = new MemoryStream();
        var result = withSymbols
            ? compilation.Emit(assembly, symbols, options: new EmitOptions(
                debugInformationFormat: DebugInformationFormat.PortablePdb, pdbFilePath: symbolsPath))
            : compilation.Emit(assembly);

        if (!result.Success)
        {
            var errors = result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            throw new InvalidOperationException(
                $"The case {assemblyName} does not compile:{Environment.NewLine}{string.Join(Environment.NewLine, errors)}");
        }

        File.WriteAllBytes(assemblyPath, assembly.ToArray());
        if (withSymbols)
        {
            File.WriteAllBytes(symbolsPath, symbols.ToArray());
        }

        return assemblyPath;
    }

    /// <summary>The assemblies of a folder that hold metadata, by their full paths.</summary>
    public static IReadOnlyList<string> ManagedAssemblies(string folder) =>
        Directory.EnumerateFiles(folder, "*.dll").Where(HasMetadata).ToList();

    private static IReadOnlyList<MetadataReference> ReadBaseClassLibrary() =>
        ManagedAssemblies(BaseClassLibraryFolder)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();

    private static bool HasMetadata(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new PEReader(stream);
        return reader.HasMetadata;
    }
}
