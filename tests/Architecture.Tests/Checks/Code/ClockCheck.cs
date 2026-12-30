using Mono.Cecil;

namespace MyBank.Architecture.Tests;

/// <summary>
/// SK4 R5, MG4 R3 (ADR 0003 point 7): in each of the projects above the hosts, and in Migration.Extract, code names no member that the table "The
/// clock" lists, and no type that it lists whole; and no type derives from TimeProvider.
/// </summary>
public static class ClockCheck
{
    private static readonly string[] Covered = [.. ModuleTable.AboveTheHosts, "Migration.Extract"];

    public static IEnumerable<CodeFailure> Run(ProjectAssembly project, ModuleCode code)
    {
        if (!Covered.Contains(project.ShortName, StringComparer.Ordinal))
        {
            yield break;
        }

        foreach (var use in code.Members.Where(use => IsRefused(use.Member)))
        {
            yield return Failure(project, use.Owner, MemberNames.Display(use.Member), use.Place);
        }

        // A member of a type refused whole is reported as the member, above.
        foreach (var use in code.Types.Where(use => !use.AsDeclaringType && IsRefusedWhole(use.Type)))
        {
            yield return Failure(project, use.Owner, TypeKinds.NameOf(use.Type), use.Place);
        }

        foreach (var type in code.SourceTypes)
        {
            var (derives, unresolved) = DerivesFromTimeProvider(type);
            if (derives)
            {
                yield return Failure(project, type, ClockTable.TimeProviderType, Place.None);
            }
            else if (unresolved is not null)
            {
                yield return AssemblyCheck.Unresolved(project, type, unresolved);
            }
        }
    }

    private static bool IsRefused(MemberReference member) =>
        ClockTable.Members.Any(rule => rule.Matches(member))
        || ClockTable.WholeTypes.Contains(MemberNames.DeclaringTypeName(member), StringComparer.Ordinal);

    private static bool IsRefusedWhole(TypeReference type) =>
        ClockTable.WholeTypes.Contains(TypeKinds.NameOf(type), StringComparer.Ordinal);

    /// <summary>
    /// Whether a type derives from TimeProvider, through any chain of base types; or, when a base type's assembly
    /// cannot be found, the name of that assembly.
    /// </summary>
    private static (bool Derives, string? Unresolved) DerivesFromTimeProvider(TypeDefinition type)
    {
        for (var baseType = type.BaseType; baseType is not null;)
        {
            if (MemberNames.ElementName(baseType) == ClockTable.TimeProviderType)
            {
                return (true, null);
            }

            TypeDefinition? resolved;
            try
            {
                resolved = baseType.Resolve();
            }
            catch (AssemblyResolutionException failure)
            {
                return (false, failure.AssemblyReference.Name);
            }

            if (resolved is null)
            {
                return (false, TypeKinds.AssemblyOf(baseType) ?? baseType.Module.Assembly.Name.Name);
            }

            baseType = resolved.BaseType;
        }

        return (false, null);
    }

    private static CodeFailure Failure(ProjectAssembly project, TypeDefinition owner, string thing, Place place) =>
        new(project.File, TypeKinds.OwnerName(owner), thing, Adr0003.Point(7), place.Source, place.Line);
}
