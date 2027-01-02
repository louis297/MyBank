using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R27 and R28: the folder of an extract.</summary>
public sealed class FolderTests : ExtractFixture
{
    [Test]
    public async Task A_folder_that_does_not_exist_is_made_for_its_owner_alone_and_so_is_each_file()
    {
        Fill();

        await IsMade();

        if (!OperatingSystem.IsWindows())
        {
            Assert.That(File.GetUnixFileMode(Folder), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));
            Assert.That(
                Directory.EnumerateFiles(Folder).Select(File.GetUnixFileMode).Distinct(), Is.EqualTo(new[] { UnixFileMode.UserRead | UnixFileMode.UserWrite }));
        }
    }

    [Test]
    public async Task An_empty_folder_is_taken_and_is_from_then_on_its_owners_alone()
    {
        Fill();
        Directory.CreateDirectory(Folder);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Folder, (UnixFileMode)0b111_101_101);
        }

        await IsMade();

        if (!OperatingSystem.IsWindows())
        {
            Assert.That(File.GetUnixFileMode(Folder), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));
        }
    }

    /// <summary>MG4 R28 and MG9 R9: once its last file is written, nothing writes into the folder of an extract or of a package.</summary>
    [TestCase("extract.json", "the folder of an extract")]
    [TestCase("control.json", "the folder of a package")]
    public async Task A_folder_in_that_of_an_extract_or_of_a_package_is_refused(string file, string why)
    {
        var whole = Directory.CreateDirectory(Path.Combine(Place, "whole")).FullName;
        await File.WriteAllTextAsync(Path.Combine(whole, file), "{}");

        await IsNotTaken(Path.Combine(whole, "extract"), why);
        await IsNotTaken(Path.Combine(whole, "deep", "down"), why);

        Assert.That(Directory.EnumerateFileSystemEntries(whole).ToList(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_folder_that_holds_a_file_is_refused_and_so_is_the_folder_of_an_extract()
    {
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(Path.Combine(Folder, "notes.txt"), "mine");

        await IsNotTaken(Folder, "is not empty");
        Assert.That(Directory.EnumerateFileSystemEntries(Folder).ToList(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_second_extract_into_the_folder_of_the_first_is_refused_and_leaves_it_as_it_is()
    {
        Fill();
        await IsMade();
        var before = Directory.EnumerateFiles(Folder).Order().Select(file => (file, File.GetLastWriteTimeUtc(file))).ToList();
        var sent = Bank.Requests.Count;

        Assert.That(await Extract(), Is.EqualTo(1));

        Assert.That(Bank.Requests, Has.Count.EqualTo(sent));
        Assert.That(Directory.EnumerateFiles(Folder).Order().Select(file => (file, File.GetLastWriteTimeUtc(file))), Is.EqualTo(before));
    }

    [Test]
    public async Task A_path_that_is_a_file_is_refused()
    {
        await File.WriteAllTextAsync(Folder, "mine");

        await IsNotTaken(Folder, "is a file");
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task A_folder_in_a_working_tree_of_git_is_refused_whether_its_entry_is_a_folder_or_a_file(bool folder)
    {
        var git = Path.Combine(Place, ".git");
        if (folder)
        {
            Directory.CreateDirectory(git);
        }
        else
        {
            await File.WriteAllTextAsync(git, "gitdir: elsewhere");
        }

        await IsNotTaken(Path.Combine(Place, "deep", "down", "extract"), "working tree of git");
    }

    [Test]
    public async Task A_working_tree_behind_a_link_is_found()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("Making a link needs a right on Windows.");
        }

        var tree = Directory.CreateDirectory(Path.Combine(Place, "tree"));
        Directory.CreateDirectory(Path.Combine(tree.FullName, ".git"));
        var inside = tree.CreateSubdirectory("inside");
        Directory.CreateSymbolicLink(Path.Combine(Place, "link"), inside.FullName);

        await IsNotTaken(Path.Combine(Place, "link", "extract"), "working tree of git");
    }

    [Test]
    public async Task A_refusal_leaves_a_folder_that_was_not_there_not_there_and_an_empty_one_empty()
    {
        Fill()[SmallBank.Used].Hold(1m);

        Assert.That(await Extract(), Is.EqualTo(1));
        Assert.That(Directory.Exists(Folder), Is.False);

        Directory.CreateDirectory(Folder);
        Assert.That(await Extract(), Is.EqualTo(1));
        Assert.That(Directory.EnumerateFileSystemEntries(Folder), Is.Empty);
    }

    private async Task IsNotTaken(string folder, string why)
    {
        Assert.That(await Extract(folder), Is.EqualTo(1));
        Assert.That(Error.ToString(), Does.Contain(folder).And.Contain(why));
        Assert.That(Bank.Requests, Is.Empty);
        Assert.That(Output.ToString(), Is.Empty);
        Error.GetStringBuilder().Clear();
    }
}
