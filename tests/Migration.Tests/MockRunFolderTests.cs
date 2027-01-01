using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG7 R4 and R7: the folder of a mock run, and which folder a run is refused.</summary>
public sealed class MockRunFolderTests : MockRunFixture
{
    [Test]
    public async Task A_folder_that_is_not_there_is_made_for_its_owner_alone()
    {
        var said = await Run();

        Assert.That(said.Exit, Is.Zero, said.Error);
        Assert.That(Directory.Exists(Folder));
        Assert.That(ModeOf(Folder), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));
    }

    [Test]
    public async Task A_folder_is_named_from_where_the_script_was_called()
    {
        var said = await RunWith(["run"]);

        Assert.That(said.Exit, Is.Zero, said.Error);
        Assert.That(Directory.Exists(Folder));
    }

    [Test]
    public async Task An_empty_folder_is_taken()
    {
        Directory.CreateDirectory(Folder);

        var said = await Run();

        Assert.That(said.Exit, Is.Zero, said.Error);
    }

    [Test]
    public async Task A_run_from_report_is_refused_a_folder_that_holds_something([Values("", "from=report")] string word)
    {
        Holds("mock-run.log");

        await IsRefused($"{Folder} is not empty", word);
    }

    [Test]
    public async Task A_file_is_no_folder([Values("", "from=load")] string word)
    {
        await File.WriteAllTextAsync(Folder, "a file");

        await IsRefused($"{Folder} is a file", word);
    }

    [Test]
    public async Task A_folder_in_a_working_tree_of_git_is_refused()
    {
        Directory.CreateDirectory(Path.Combine(Place, ".git"));

        await IsRefused($"{Folder} lies in a working tree of git ({Place})");
    }

    [Test]
    public async Task A_folder_behind_a_link_into_a_working_tree_of_git_is_refused()
    {
        var tree = Directory.CreateDirectory(Path.Combine(Place, "tree")).FullName;
        Directory.CreateDirectory(Path.Combine(tree, ".git"));
        Directory.CreateDirectory(Path.Combine(tree, "inside"));
        Directory.CreateSymbolicLink(Path.Combine(Place, "link"), Path.Combine(tree, "inside"));

        var said = await RunWith([Path.Combine(Place, "link", "run")]);

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(said.Error, Does.Contain("lies in a working tree of git"));
    }

    [Test]
    public async Task A_later_part_goes_on_in_a_folder_that_exists()
    {
        await IsRefused($"{Folder} does not exist", "from=profile");
    }

    [TestCase("from=extract", "control-report.txt")]
    [TestCase("from=profile", "extract", "control-report.txt")]
    [TestCase("from=package", "extract", "control-report.txt")]
    [TestCase("from=reset", "package")]
    [TestCase("from=reference-data", "package")]
    [TestCase("from=load", "package")]
    [TestCase("from=reconcile", "package")]
    public async Task A_later_part_needs_what_it_and_the_parts_after_it_read(string word, params string[] needed)
    {
        foreach (var lacking in needed)
        {
            if (Directory.Exists(Folder))
            {
                Directory.Delete(Folder, recursive: true);
            }

            Holds([.. needed.Except([lacking])]);

            await IsRefused($"{Folder} has no {lacking}", word);
        }

        Directory.Delete(Folder, recursive: true);
        Holds([.. needed, "mock-run.log"]);
        var said = await Run(word);
        Assert.That(said.Exit, Is.Zero, said.Error);
    }

    [TestCase("from=extract", "extract", "control-report.txt")]
    [TestCase("from=profile", "profile.txt", "extract", "control-report.txt")]
    [TestCase("from=package", "package", "extract", "control-report.txt")]
    [TestCase("from=package", "reconciliation.txt", "extract", "control-report.txt")]
    [TestCase("from=reset", "reconciliation.txt", "package")]
    [TestCase("from=reconcile", "reconciliation.txt", "package")]
    public async Task A_later_part_writes_over_nothing(string word, string there, params string[] needed)
    {
        Holds([.. needed, there]);

        await IsRefused($"{Folder} holds {there}", word);
    }

    [Test]
    public async Task What_no_part_of_the_run_writes_may_lie_there()
    {
        Holds("extract", "control-report.txt", "profile.txt", "notes of a hand");

        var said = await Run("from=package");

        Assert.That(said.Exit, Is.Zero, said.Error);
    }

    private async Task IsRefused(string because, string word = "")
    {
        var before = Entries();

        var said = await (word.Length == 0 ? Run() : Run(word));

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(said.Error, Does.Contain(because));
        Assert.That(said.ErrorLines, Has.Length.EqualTo(1));
        Assert.That(said.Output, Is.Empty);
        Assert.That(Tools.Calls.Select(call => call.Tool).Distinct(), Is.SubsetOf(new[] { "aspire", "curl" }));
        Assert.That(Entries(), Is.EqualTo(before), "nothing was written");
    }

    private string[] Entries() => Directory.Exists(Folder) ? [.. Directory.EnumerateFileSystemEntries(Folder, "*", SearchOption.AllDirectories).Order()] : [];
}
