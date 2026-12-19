using Mono.Cecil;

namespace MyBank.Architecture.Tests;

/// <summary>
/// SK4 R3: domain code names only a type of the base class library, a type of Primitives, domain code of any
/// project, and a type the compiler wrote into its own assembly (ADR 0001 point 14).
/// </summary>
public static class DomainCheck
{
    private const string Primitives = "Primitives";
    private const string PrimitivesAssembly = "MyBank.Primitives";

    public static IEnumerable<CodeFailure> Run(ProjectAssembly project, ModuleCode code, TypeKinds kinds) =>
        from use in code.Types
        where TypeKinds.IsDomainCode(use.Owner) && !MayName(project, use.Type, kinds)
        select new CodeFailure(
            project.File, TypeKinds.NameOf(use.Owner), TypeKinds.NameOf(use.Type), Adr0001.Point(14),
            use.Place.Source, use.Place.Line);

    private static bool MayName(ProjectAssembly project, TypeReference type, TypeKinds kinds) => kinds.OriginOf(type) switch
    {
        TypeOrigin.BaseClassLibrary => true,
        TypeOrigin.OwnAssembly => project.ShortName == Primitives
            || TypeKinds.IsDomainCode(type)
            || (type.Resolve() is { } definition && TypeKinds.IsCompilerWritten(definition)),
        TypeOrigin.OtherProject => TypeKinds.AssemblyOf(type) == PrimitivesAssembly || TypeKinds.IsDomainCode(type),
        _ => false,
    };
}
