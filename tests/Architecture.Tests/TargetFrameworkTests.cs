using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>SK1 R4: no project file sets a target framework of its own.</summary>
public sealed class TargetFrameworkTests
{
    private static readonly string[] Projects = [Src("Channels"), TestProject("Testing")];

    [Test]
    public void A_project_file_that_sets_a_target_framework_is_a_failure(
        [ValueSource(nameof(Projects))] string project,
        [Values("TargetFramework", "TargetFrameworks")] string property)
    {
        using var tree = Full();
        tree.Project(project).Elements.Add($"<PropertyGroup><{property}>net10.0</{property}></PropertyGroup>");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(project, $"a {property} of its own", "ADR 0001 point 2"),
        }));
    }
}
