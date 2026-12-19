using System.Text.RegularExpressions;
using Mono.Cecil;

namespace MyBank.Architecture.Tests;

/// <summary>Where a type named by code comes from (SK4 R3).</summary>
public enum TypeOrigin
{
    /// <summary>The assembly whose code names it.</summary>
    OwnAssembly,

    /// <summary>An assembly of the shared framework Microsoft.NETCore.App.</summary>
    BaseClassLibrary,

    /// <summary>The assembly of another project under src/.</summary>
    OtherProject,

    /// <summary>Anything else: a package, the shared framework of ASP.NET Core.</summary>
    Elsewhere,
}

/// <summary>What the code checks need to know about a type: where it comes from, and whether it is domain code.</summary>
public sealed class TypeKinds
{
    private const string CompilerGenerated = "System.Runtime.CompilerServices.CompilerGeneratedAttribute";
    private const string Embedded = "Microsoft.CodeAnalysis.EmbeddedAttribute";
    private const string DomainSegment = "Domain";

    /// <summary>
    /// The part the compiler puts before the name of a <c>file</c> type: the file's name in angle brackets, then
    /// <c>F</c>, a checksum of the file and two underscores.
    /// </summary>
    private static readonly Regex FileTypePrefix = new(@"<[^<>]*>F[0-9A-Fa-f]+__", RegexOptions.CultureInvariant);

    private static readonly Lazy<HashSet<string>> BaseClassLibraryNames = new(() =>
        Directory.EnumerateFiles(CaseCompiler.BaseClassLibraryFolder, "*.dll")
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase));

    private readonly HashSet<string> _projectAssemblyNames;

    public TypeKinds(IEnumerable<ProjectAssembly> assemblies)
    {
        _projectAssemblyNames = assemblies
            .Select(assembly => Path.GetFileNameWithoutExtension(assembly.AssemblyPath))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The name of the assembly a type comes from, or null for a type of the module that names it.</summary>
    public static string? AssemblyOf(TypeReference type) => Outermost(type).Scope switch
    {
        AssemblyNameReference assembly => assembly.Name,
        _ => null,
    };

    public TypeOrigin OriginOf(TypeReference type) => AssemblyOf(type) switch
    {
        null => TypeOrigin.OwnAssembly,
        var name when BaseClassLibraryNames.Value.Contains(name) => TypeOrigin.BaseClassLibrary,
        var name when _projectAssemblyNames.Contains(name) => TypeOrigin.OtherProject,
        _ => TypeOrigin.Elsewhere,
    };

    /// <summary>The type at the top of a chain of nested types.</summary>
    public static TypeReference Outermost(TypeReference type)
    {
        while (type.DeclaringType is not null)
        {
            type = type.DeclaringType;
        }

        return type;
    }

    /// <summary>The namespace of a type, which for a nested type is the namespace of the type it is in.</summary>
    public static string NamespaceOf(TypeReference type) => Outermost(type).Namespace;

    /// <summary>Whether a type is domain code: its namespace has a segment named exactly "Domain" (SK4, "domain code").</summary>
    public static bool IsDomainCode(TypeReference type) =>
        NamespaceOf(type).Split('.').Contains(DomainSegment, StringComparer.Ordinal);

    /// <summary>
    /// A type's full name, with '+' between a nested type and the type it is in, and a <c>file</c> type by the name
    /// the source gave it.
    /// </summary>
    public static string NameOf(TypeReference type) => FileTypePrefix.Replace(type.FullName.Replace('/', '+'), string.Empty);

    /// <summary>The name a failure gives the type whose code it is: the assembly, for the module's own type.</summary>
    public static string OwnerName(TypeDefinition owner) => IsModuleType(owner) ? "the assembly" : NameOf(owner);

    /// <summary>Whether a type is <c>&lt;Module&gt;</c>, the type every module holds for code of no type.</summary>
    public static bool IsModuleType(TypeDefinition type) =>
        type.DeclaringType is null && type.Namespace.Length == 0 && type.Name == "<Module>";

    /// <summary>
    /// Whether the compiler made a type of its own: for a lambda, an iterator, an async method, an anonymous type,
    /// or what it embeds in the assembly.
    /// </summary>
    public static bool IsCompilerGenerated(TypeDefinition type) =>
        (type.Name.StartsWith('<') && !FileTypePrefix.IsMatch(type.Name))
        || type.CustomAttributes.Any(attribute =>
            attribute.AttributeType.FullName is CompilerGenerated or Embedded);

    /// <summary>Whether a type, or a type it is nested in, is one the compiler made.</summary>
    public static bool IsCompilerWritten(TypeDefinition type)
    {
        for (var current = type; current is not null; current = current.DeclaringType)
        {
            if (IsCompilerGenerated(current))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The type whose code a type's code is: the nearest type, from the type itself outwards, that the compiler did
    /// not make. A type the compiler made at the top level is its own owner.
    /// </summary>
    public static TypeDefinition OwnerOf(TypeDefinition type)
    {
        while (type.DeclaringType is not null && IsCompilerGenerated(type))
        {
            type = type.DeclaringType;
        }

        return type;
    }
}
