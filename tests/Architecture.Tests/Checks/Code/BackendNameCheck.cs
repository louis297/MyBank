using Mono.Cecil;

namespace MyBank.Architecture.Tests;

/// <summary>
/// CH9 R6, MG4 R3 (ADR 0001 point 9): Fineract's name stands in two projects, its adapter and the extract part of the
/// migration tool. In each of the other projects above the hosts, and in Migration, no literal holds it and no type has it
/// in its full name, in any letter case.
/// </summary>
public static class BackendNameCheck
{
    private const string Name = "fineract";

    /// <summary>The projects that are looked into: those above the hosts but the adapter, and the command of the migration tool.</summary>
    private static readonly string[] LookedInto = [.. ModuleTable.AboveTheHosts.Except(["Backends.Fineract"]), "Migration"];

    public static IEnumerable<CodeFailure> Run(ProjectAssembly project, ModuleCode code)
    {
        if (!LookedInto.Contains(project.ShortName, StringComparer.Ordinal))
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
