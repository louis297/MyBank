using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>SK1 R1: one solution, MyBank.slnx, that lists every project file under src/ and tests/ and nothing else.</summary>
public sealed class SolutionTests
{
    private const string NotListed = "a project file that MyBank.slnx does not list";

    [Test]
    public void The_full_tree_has_no_failure()
    {
        using var tree = Full();

        Assert.That(tree.Failures(), Is.Empty);
    }

    [Test]
    public void A_project_under_src_that_the_solution_does_not_list_is_a_failure()
    {
        using var tree = Full();
        tree.Unlist(Src("Channels"));

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(Src("Channels"), NotListed, "ADR 0001 point 3"),
        }));
    }

    [Test]
    public void A_project_under_tests_that_the_solution_does_not_list_is_a_failure()
    {
        using var tree = Full();
        tree.Unlist(TestProject("Testing"));

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(TestProject("Testing"), NotListed, "ADR 0001 point 3"),
        }));
    }

    [Test]
    public void A_solution_that_lists_a_project_under_legacy_is_a_failure()
    {
        const string legacyProject = "legacy/src/Generator/MyBank.Legacy.Generator.csproj";
        using var tree = Full();
        tree.AddFile(legacyProject, """<Project Sdk="Microsoft.NET.Sdk" />""").ListInSolution(legacyProject);

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure("MyBank.slnx", $"lists {legacyProject}, which is under legacy/", "ADR 0001 point 47"),
        }));
    }

    [TestCase("bin")]
    [TestCase("obj")]
    public void A_project_file_inside_a_build_output_folder_is_not_looked_at(string folder)
    {
        using var tree = Full();
        tree.AddProject($"src/Channels/{folder}/Debug/MyBank.Channels.csproj", listInSolution: false);
        tree.AddProject($"tests/Testing/{folder}/MyBank.Other.csproj", listInSolution: false);

        Assert.That(tree.Failures(), Is.Empty);
    }
}
