using Mono.Cecil;

namespace MyBank.Architecture.Tests;

/// <summary>
/// CH9 R6 (ADR 0001 point 9): Fineract's name stays in its adapter. In each of the projects above the hosts but
/// Backends.Fineract, no literal holds it and no type has it in its full name, in any letter case.
/// </summary>
public static class BackendNameCheck
{
    private const string Name = "fineract";
    private const string Adapter = "Backends.Fineract";

    public static IEnumerable<CodeFailure> Run(ProjectAssembly project, ModuleCode code)
    {
        if (project.ShortName == Adapter || !ModuleTable.AboveTheHosts.Contains(project.ShortName, StringComparer.Ordinal))
        {
            return [];
        }

        var literals = code.Literals.Where(use => HoldsTheName(use.Text)).Select(use => Failure(project, use.Owner, "a literal that holds Fineract's name", use.Place));
        var types = code.SourceTypes.Where(type => HoldsTheName(type.FullName)).Select(type => Failure(project, type, "a type with Fineract's name", Place.None));
        return literals.Concat(types);
    }

    private static bool HoldsTheName(string text) => text.Contains(Name, StringComparison.OrdinalIgnoreCase);

    private static CodeFailure Failure(ProjectAssembly project, TypeDefinition owner, string thing, Place place) =>
        new(project.File, TypeKinds.OwnerName(owner), thing, Adr0001.Point(9), place.Source, place.Line);
}
