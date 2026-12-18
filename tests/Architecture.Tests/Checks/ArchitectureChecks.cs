namespace MyBank.Architecture.Tests;

/// <summary>The checks of the architecture test that read project files (ADR 0001 point 44, first part).</summary>
public static class ArchitectureChecks
{
    /// <summary>Runs every check on the repository at <paramref name="root"/> and returns every failure found.</summary>
    public static IReadOnlyList<Failure> All(string root)
    {
        var scan = RepositoryScan.Read(root);

        return
        [
            .. SolutionCheck.Run(scan),
            .. ProjectLayoutCheck.Run(scan),
            .. TargetFrameworkCheck.Run(scan),
            .. ReferenceDeclarationCheck.Run(scan),
            .. AllowedReferenceCheck.Run(scan),
            .. PackageCheck.Run(scan),
            .. LegacyPathCheck.Run(scan),
        ];
    }
}
