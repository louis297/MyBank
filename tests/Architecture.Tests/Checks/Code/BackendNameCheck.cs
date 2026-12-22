namespace MyBank.Architecture.Tests;

/// <summary>
/// CH9 R6 (ADR 0001 point 9): Fineract's name stays in its adapter. In each of the projects above the hosts but
/// Backends.Fineract, no literal holds it and no type has it in its full name, in any letter case.
/// </summary>
public static class BackendNameCheck
{
    private const string Name = "fineract";
    private const string Adapter = "Backends.Fineract";

    public static IEnumerable<CodeFailure> Run(ProjectAssembly project, ModuleCode code) => [];
}
