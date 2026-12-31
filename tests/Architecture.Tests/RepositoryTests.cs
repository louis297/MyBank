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

    /// <summary>
    /// MG4 R1 and R2, and MG5 R1: the migration tool and its extract part, each with its test project, as the solution lists them. The tool references what it
    /// composes the core of, and closes no date.
    /// </summary>
    [Test]
    public void The_migration_tool_references_the_core_that_it_composes_and_its_extract_part_nothing()
    {
        var scan = RepositoryScan.Read(RepositoryRoot.Find());
        string[] projects = [Src("Migration"), Src("Migration.Extract"), TestProject("Migration.Tests"), TestProject("Migration.Extract.Tests")];

        var solution = File.ReadAllText(Path.Combine(scan.Root, RepositoryRoot.SolutionFileName));
        Assert.That(scan.ProjectFiles.Select(file => file.RelativePath), Is.SupersetOf(projects));
        Assert.That(projects.Where(project => !solution.Contains($"\"{project}\"", StringComparison.Ordinal)), Is.Empty);
        var tool = scan.ProjectFiles.Single(file => file.RelativePath == projects[0]);
        var extract = scan.ProjectFiles.Single(file => file.RelativePath == projects[1]);
        string[] referenced = ["Primitives", "Platform", "Core.Ledger", "Core.Products", "Core.Accounts", "Core.Interest", "SchemaApplicator", "Migration.Extract"];
        Assert.That(
            tool.Elements("ProjectReference").Select(element => (string?)element.Attribute("Include")), Is.EqualTo(referenced.Select(name => $"../{name}/MyBank.{name}.csproj")));
        Assert.That(extract.Elements("ProjectReference"), Is.Empty);
        foreach (var file in new[] { tool, extract })
        {
            Assert.That(file.Elements("PackageReference").Concat(file.Elements("FrameworkReference")), Is.Empty, file.RelativePath);
        }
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
