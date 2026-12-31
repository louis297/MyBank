using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG9 R1 to R3: the verb <c>package</c>, what it reads and in which order, and the folder that it writes into.</summary>
public sealed class PackageVerbTests : PackageFixture
{
    [Test]
    public async Task An_extract_and_a_control_report_are_taken()
    {
        Write();

        Assert.That(await Package(batchNumber: "42"), Is.Zero, Error);

        Assert.That(Error, Is.Empty);
        Assert.That(Output, Does.StartWith("as-at 2026-12-05\nbatch 42\n"));
    }

    [Test]
    public async Task An_empty_folder_is_taken()
    {
        Write();
        Directory.CreateDirectory(Folder);

        Assert.That(await Package(), Is.Zero, Error);
    }

    [Test]
    public async Task A_folder_that_holds_a_file_is_refused_and_so_is_a_path_that_is_a_file()
    {
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(Path.Combine(Folder, "notes.txt"), "mine");
        await File.WriteAllTextAsync(Path.Combine(Place, "file"), "mine");

        await IsNotTaken(Folder, "is not empty");
        await IsNotTaken(Path.Combine(Place, "file"), "is a file");
    }

    [TestCase("tree")]
    [TestCase("tree/deep/down")]
    public async Task A_folder_in_a_working_tree_of_git_is_refused(string folder)
    {
        Directory.CreateDirectory(Path.Combine(Place, "tree", ".git"));

        await IsNotTaken(Path.Combine(Place, folder, "package"), "working tree of git");
    }

    [TestCase("")]
    [TestCase("below")]
    [TestCase("below/deep")]
    public async Task The_folder_of_an_extract_is_refused_and_so_is_one_in_it(string below)
    {
        WrittenExtract.Small().Write(Path.Combine(Place, "another"));

        await IsNotTaken(Path.Combine(Place, "another", below), "folder of an extract");
    }

    [Test]
    public async Task An_extract_that_the_reader_refuses_refuses_the_verb_with_its_message()
    {
        Write();
        await File.AppendAllTextAsync(Path.Combine(ExtractFolder, "accounts.jsonl"), "\n");
        await IsRefused("accounts.jsonl: it has", "No package was written.");

        Directory.Delete(ExtractFolder, recursive: true);
        await IsRefused("extract.json", "is not an extract");
    }

    [Test]
    public async Task The_extract_is_read_before_the_control_report()
    {
        await IsRefused("is not an extract");

        Assert.That(Error, Does.Not.Contain(ReportFile));
    }

    [Test]
    public async Task A_control_report_that_is_not_there_is_refused()
    {
        WrittenExtract.Small().Write(ExtractFolder);

        await IsRefused(ReportFile, "No package was written.");
    }

    [Test]
    public async Task A_control_report_that_the_reader_refuses_refuses_the_verb_with_its_message()
    {
        Write(report: WrittenReport.Small().With("tax-numbers 3"));

        await IsRefused("The control report, line 6:", "No package was written.");
    }

    [Test]
    public async Task A_control_report_as_at_another_date_than_the_extract_is_refused()
    {
        var extract = WrittenExtract.Small();
        extract.AsAt = new DateOnly(2026, 12, 6);
        Write(extract);

        await IsRefused("2026-12-05", "2026-12-06");
    }

    [Test]
    public async Task A_control_report_with_a_word_that_the_mapping_does_not_have_is_refused()
    {
        var report = WrittenReport.Small();
        report.Blocked["dormant"] = 1;
        Write(report: report);

        await IsRefused("The control report, line 9:");
    }

    [Test]
    public async Task A_refusal_leaves_an_empty_folder_empty()
    {
        Write(report: WrittenReport.Small().With("tax-numbers 3"));
        Directory.CreateDirectory(Folder);

        Assert.That(await Package(), Is.EqualTo(1));

        Assert.That(Directory.EnumerateFileSystemEntries(Folder), Is.Empty);
    }

    /// <summary>The folder is refused before anything is read: neither the extract nor the control report is there.</summary>
    private async Task IsNotTaken(string folder, string why)
    {
        var before = Held(folder);

        Assert.That(await Package(folder), Is.EqualTo(1));

        Assert.That(Error, Does.Contain(folder.TrimEnd('/')).And.Contain(why).And.Not.Contain(ExtractFolder).And.Not.Contain(ReportFile));
        Assert.That(Output, Is.Empty);
        Assert.That(Held(folder), Is.EqualTo(before));
    }
}
