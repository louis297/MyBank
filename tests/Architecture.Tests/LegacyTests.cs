using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>SK1 R9: no path leads from src/ or tests/ into legacy/, nor from legacy/ into src/ or tests/.</summary>
public sealed class LegacyTests
{
    private const string Generator = "legacy/src/Generator/MyBank.Legacy.Generator.csproj";
    private const string Probe = "legacy/src/Probe/MyBank.Legacy.Probe.csproj";

    [Test]
    public void A_project_under_src_that_compiles_a_file_from_legacy_is_a_failure()
    {
        const string include = """..\..\legacy\Shared\Seed.cs""";
        using var tree = Full();
        tree.Project(Src("Channels")).Items.Add($"""<Compile Include="{include}" />""");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src("Channels"), $"a path into legacy/: {include}", "ADR 0001 point 48"),
        }));
    }

    [Test]
    public void A_project_under_tests_with_a_reference_into_legacy_is_a_failure()
    {
        const string include = "../../" + Generator;
        using var tree = Full();
        tree.AddFile(Generator, LegacyProject());
        tree.Project(TestProject("Testing")).Items.Add($"""<ProjectReference Include="{include}" />""");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(TestProject("Testing"), $"a path into legacy/: {include}", "ADR 0001 point 48"),
        }));
    }

    [Test]
    public void A_directory_build_props_at_the_root_with_a_path_into_legacy_is_a_failure()
    {
        using var tree = Full();
        tree.AddFile("Directory.Build.props", """
            <Project>
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <SeedFolder>legacy/seed</SeedFolder>
              </PropertyGroup>
            </Project>
            """);

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure("Directory.Build.props", "a path into legacy/: legacy/seed", "ADR 0001 point 48"),
        }));
    }

    [TestCase("../../../src/Primitives/MyBank.Primitives.csproj", "src")]
    [TestCase("../../../tests/Testing/MyBank.Testing.csproj", "tests")]
    public void A_project_under_legacy_with_a_reference_into_src_or_tests_is_a_failure(string include, string area)
    {
        using var tree = Full();
        tree.AddFile(Generator, LegacyProject($"""<ProjectReference Include="{include}" />"""));

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Generator, $"a path from legacy/ into {area}/: {include}", "ADR 0001 point 48"),
        }));
    }

    [Test]
    public void A_shared_build_file_under_legacy_with_a_path_into_src_is_a_failure()
    {
        const string path = "../src/Primitives";
        using var tree = Full();
        tree.AddFile("legacy/Directory.Build.props", $"<Project><PropertyGroup><Shared>{path}</Shared></PropertyGroup></Project>");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure("legacy/Directory.Build.props", $"a path from legacy/ into src/: {path}", "ADR 0001 point 48"),
        }));
    }

    [Test]
    public void A_project_under_legacy_that_references_another_under_legacy_is_not_a_failure()
    {
        using var tree = Full();
        tree.AddFile(Probe, LegacyProject());
        tree.AddFile(Generator, LegacyProject("""<ProjectReference Include="../Probe/MyBank.Legacy.Probe.csproj" />"""));

        Assert.That(tree.Failures(), Is.Empty);
    }

    [Test]
    public void A_tree_with_no_legacy_folder_has_no_failure()
    {
        using var tree = Full();
        var root = tree.Write();

        Assert.That(Directory.Exists(Path.Combine(root, "legacy")), Is.False);
        Assert.That(ArchitectureChecks.All(root), Is.Empty);
    }

    private static string LegacyProject(string items = "") =>
        $"""<Project Sdk="Microsoft.NET.Sdk"><ItemGroup>{items}</ItemGroup></Project>""";
}
