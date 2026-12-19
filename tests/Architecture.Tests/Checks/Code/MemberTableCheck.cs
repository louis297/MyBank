namespace MyBank.Architecture.Tests;

/// <summary>
/// SK4 R7 and R8: in every project except Primitives, code names no member that the table "Conversions" lists
/// (ADR 0004 point 10), and none that the table "Rounding" lists (ADR 0004 point 25).
/// </summary>
public static class MemberTableCheck
{
    private const string Primitives = "Primitives";

    public static IEnumerable<CodeFailure> Conversions(ProjectAssembly project, ModuleCode code) =>
        Run(project, code, ConversionTable.Members, Adr0004.Point(10));

    public static IEnumerable<CodeFailure> Rounding(ProjectAssembly project, ModuleCode code) =>
        Run(project, code, RoundingTable.Members, Adr0004.Point(25));

    private static IEnumerable<CodeFailure> Run(
        ProjectAssembly project, ModuleCode code, IReadOnlyList<MemberRule> table, string adrPoint) =>
        project.ShortName == Primitives
            ? []
            : from use in code.Members
              where table.Any(rule => rule.Matches(use.Member))
              select new CodeFailure(
                  project.File, TypeKinds.OwnerName(use.Owner), MemberNames.Display(use.Member), adrPoint,
                  use.Place.Source, use.Place.Line);
}
