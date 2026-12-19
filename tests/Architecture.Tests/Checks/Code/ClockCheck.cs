using Mono.Cecil;

namespace MyBank.Architecture.Tests;

/// <summary>
/// SK4 R5 (ADR 0003 point 7): in each of the projects above the hosts, code names no member that the table "The
/// clock" lists, and no type that it lists whole; and no type derives from TimeProvider.
/// </summary>
public static class ClockCheck
{
    public static IEnumerable<CodeFailure> Run(ProjectAssembly project, ModuleCode code)
    {
        if (!ModuleTable.AboveTheHosts.Contains(project.ShortName, StringComparer.Ordinal))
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

        foreach (var type in code.SourceTypes.Where(DerivesFromTimeProvider))
        {
            yield return Failure(project, type, ClockTable.TimeProviderType, Place.None);
        }
    }

    private static bool IsRefused(MemberReference member) =>
        ClockTable.Members.Any(rule => rule.Matches(member))
        || ClockTable.WholeTypes.Contains(MemberNames.DeclaringTypeName(member), StringComparer.Ordinal);

    private static bool IsRefusedWhole(TypeReference type) =>
        ClockTable.WholeTypes.Contains(TypeKinds.NameOf(type), StringComparer.Ordinal);

    private static bool DerivesFromTimeProvider(TypeDefinition type)
    {
        for (var baseType = type.BaseType; baseType is not null;)
        {
            if (MemberNames.ElementName(baseType) == ClockTable.TimeProviderType)
            {
                return true;
            }

            try
            {
                baseType = baseType.Resolve()?.BaseType;
            }
            catch (AssemblyResolutionException)
            {
                return false;
            }
        }

        return false;
    }

    private static CodeFailure Failure(ProjectAssembly project, TypeDefinition owner, string thing, Place place) =>
        new(project.File, TypeKinds.OwnerName(owner), thing, Adr0003.Point(7), place.Source, place.Line);
}
