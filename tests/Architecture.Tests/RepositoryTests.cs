using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>
/// SK1 R10 and SK4 R11: every failure is reported, and the real repository has none, neither in its project
/// files nor in its code.
/// </summary>
public sealed class RepositoryTests
{
    [Test]
    public void A_case_with_two_broken_rules_reports_both_failures()
    {
        using var tree = Full();
        tree.Unlist(Src("Payments"));
        tree.Project(Src("Channels")).Elements.Add("<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src("Payments"), "a project file that MyBank.slnx does not list", "ADR 0001 point 3"),
            new Failure(Src("Channels"), "a TargetFramework of its own", "ADR 0001 point 2"),
        }));
    }

    [Test]
    public void The_real_repository_has_no_failure()
    {
        var root = RepositoryRoot.Find();
        var failures = ArchitectureChecks.All(root)
            .Concat(CodeChecks.All(root, AssemblyRecord.FromTestAssembly(root)).Select(failure => failure.ToFailure()))
            .ToList();

        Assert.That(failures, Is.Empty, string.Join(Environment.NewLine, failures));
    }
}
