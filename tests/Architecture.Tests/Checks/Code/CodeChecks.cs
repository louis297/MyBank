namespace MyBank.Architecture.Tests;

/// <summary>The checks of the architecture test that read code (ADR 0001 point 44, second part; SK4).</summary>
public static class CodeChecks
{
    /// <summary>
    /// Runs every code check on the repository at <paramref name="root"/>, reading each project's assembly where
    /// <paramref name="record"/> says it is, and returns every failure found.
    /// </summary>
    public static IReadOnlyList<CodeFailure> All(string root, IReadOnlyDictionary<string, string> record)
    {
        var scan = RepositoryScan.Read(root);
        var (failures, assemblies) = AssemblyCheck.Run(scan, record);
        var found = new List<CodeFailure>(failures);

        var owners = TableOwners.Read(scan.Root);
        var kinds = new TypeKinds(assemblies);
        using var reading = new AssemblyReading(assemblies, scan.Root);
        foreach (var assembly in assemblies)
        {
            using var module = reading.Open(assembly);
            var code = ModuleCode.Read(module, scan.Root);
            found.AddRange(DomainCheck.Run(assembly, code, kinds));
            found.AddRange(ClockCheck.Run(assembly, code));
            found.AddRange(ServerClockLiteralCheck.Run(assembly, code));
            found.AddRange(MemberTableCheck.Conversions(assembly, code));
            found.AddRange(MemberTableCheck.Rounding(assembly, code));
            found.AddRange(MemberTableCheck.SchemaChange(assembly, code));
            found.AddRange(TableLiteralCheck.Run(assembly, code, owners));
            found.AddRange(BackendNameCheck.Run(assembly, code));
            found.AddRange(AssemblyCheck.Unresolved(assembly, code));
        }

        return found.Distinct().ToList();
    }
}
