using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>SK1 R2: where a project sits and what it is called.</summary>
public sealed class ProjectLayoutTests
{
    [Test]
    public void A_short_name_that_is_not_in_the_table_is_a_failure()
    {
        const string project = "src/Reporting/MyBank.Reporting.csproj";
        using var tree = Full();
        tree.AddProject(project);

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(project, "a project named Reporting, which is not in the table", "ADR 0001 point 44"),
        }));
    }

    [Test]
    public void A_project_with_two_things_wrong_gives_a_failure_for_each()
    {
        const string project = "src/Reporting/Reporting.csproj";
        using var tree = Full();
        tree.AddProject(project);

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(project, "a project file that is not named MyBank.Reporting.csproj after its folder", "ADR 0001 point 3"),
            new Failure(project, "a project named Reporting, which is not in the table", "ADR 0001 point 44"),
        }));
    }

    [Test]
    public void A_file_name_that_does_not_match_its_folder_is_a_failure()
    {
        const string project = "src/Channels/Channels.csproj";
        using var tree = Full();
        tree.RenameProjectFile(Src("Channels"), "Channels.csproj");

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(project, "a project file that is not named MyBank.Channels.csproj after its folder", "ADR 0001 point 3"),
        }));
    }

    [Test]
    public void A_second_project_file_in_the_folder_of_a_project_is_a_failure()
    {
        const string project = "src/Channels/MyBank.Channels.Api.csproj";
        using var tree = Full();
        tree.AddProject(project);

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(project, "a second project file in src/Channels/", "ADR 0001 point 3"),
        }));
    }

    [Test]
    public void A_project_file_below_the_folder_of_a_project_is_a_failure()
    {
        const string project = "src/Channels/Parts/MyBank.Channels.Parts.csproj";
        using var tree = Full();
        tree.AddProject(project);

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(project, "a project file that is not in a folder of its own directly under src/", "ADR 0001 point 3"),
        }));
    }

    [Test]
    public void A_test_project_whose_file_name_does_not_match_its_folder_is_a_failure()
    {
        const string project = "tests/Ledger.Tests/Ledger.csproj";
        using var tree = Full();
        tree.AddProject(project);

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(project, "a project file that is not named MyBank.Ledger.Tests.csproj after its folder", "ADR 0001 point 46"),
        }));
    }

    [Test]
    public void A_project_file_of_another_language_is_a_failure()
    {
        const string project = "src/Payments/MyBank.Payments.fsproj";
        using var tree = Full();
        tree.AddProject(project, listInSolution: false);

        Assert.That(tree.Failures(), Is.EquivalentTo(new[]
        {
            new Failure(project, "a project file in a language other than C#", "ADR 0001 point 2"),
        }));
    }
}
