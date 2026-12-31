using System.Security.Cryptography;
using MyBank.FineractStandIn;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG2 R1, R3 and R4: the verb <c>profile</c>, the file that it writes, and that one extract gives one data profile.</summary>
public sealed class ProfileVerbTests : ProfileFixture
{
    [Test]
    public async Task The_verb_writes_the_date_the_records_what_was_found_and_the_hash_of_the_file()
    {
        WrittenExtract.Small().Write(Folder);

        Assert.That(await Profile(), Is.Zero, Error);

        Assert.That(Error, Is.Empty);
        Assert.That(Output, Is.EqualTo($"as-at 2026-12-05\nrecords 30\nfound 0\nprofile {Hash(ProfileFile)}\n"));
    }

    [Test]
    public async Task The_profile_begins_with_its_form_the_extract_the_date_and_the_records_of_each_file()
    {
        var lines = await LinesOf(WrittenExtract.Small());

        Assert.That(lines.Take(10), Is.EqualTo(new[]
        {
            "data-profile 1",
            $"extract {Hash(Path.Combine(Folder, "extract.json"))}",
            "as-at 2026-12-05",
            "records accounts.jsonl 4",
            "records customers.jsonl 3",
            "records gl-accounts.jsonl 8",
            "records identifiers.jsonl 3",
            "records products.jsonl 2",
            "records taxes.jsonl 2",
            "records transactions.jsonl 8",
        }));
    }

    [Test]
    public async Task An_extract_that_the_verb_extract_wrote_is_read()
    {
        await using var bank = await StandIn.Start();
        SmallBank.Fill(bank);
        await ExtractedBank.Write(bank, Folder);

        Assert.That(await Profile(), Is.Zero, Error);

        Assert.That(ProfileLines().Skip(3).Take(7), Is.EqualTo(new[]
        {
            "records accounts.jsonl 5",
            "records customers.jsonl 3",
            "records gl-accounts.jsonl 16",
            "records identifiers.jsonl 2",
            "records products.jsonl 2",
            "records taxes.jsonl 1",
            "records transactions.jsonl 11",
        }));
    }

    [Test]
    public async Task A_file_that_exists_is_refused_and_left_as_it_is()
    {
        WrittenExtract.Small().Write(Folder);
        await File.WriteAllTextAsync(ProfileFile, "mine");

        await IsNotTaken(ProfileFile, "exists");

        Assert.That(await File.ReadAllTextAsync(ProfileFile), Is.EqualTo("mine"));
    }

    [Test]
    public async Task A_file_in_a_folder_that_does_not_exist_is_refused()
    {
        WrittenExtract.Small().Write(Folder);

        await IsNotTaken(Path.Combine(Place, "nowhere", "profile.txt"), "nowhere");

        Assert.That(Directory.Exists(Path.Combine(Place, "nowhere")), Is.False);
    }

    [TestCase("tree")]
    [TestCase("tree/deep/down")]
    public async Task A_file_in_a_working_tree_of_git_is_refused(string folder)
    {
        WrittenExtract.Small().Write(Folder);
        Directory.CreateDirectory(Path.Combine(Place, "tree", ".git"));
        Directory.CreateDirectory(Path.Combine(Place, folder));

        await IsNotTaken(Path.Combine(Place, folder, "profile.txt"), "working tree of git");
    }

    [TestCase("")]
    [TestCase("below")]
    public async Task A_file_in_the_folder_of_an_extract_is_refused(string below)
    {
        WrittenExtract.Small().Write(Folder);
        Directory.CreateDirectory(Path.Combine(Folder, below));

        await IsNotTaken(Path.Combine(Folder, below, "profile.txt"), "folder of an extract");
    }

    /// <summary>The refusal of the file comes first: the folder of the extract is not even there.</summary>
    [Test]
    public async Task Where_the_file_may_lie_is_looked_at_before_the_extract_is_read()
    {
        await File.WriteAllTextAsync(ProfileFile, "mine");

        Assert.That(await Profile(), Is.EqualTo(1));

        Assert.That(Error, Does.Contain("exists").And.Not.Contain("extract.json"));
    }

    /// <summary>MG9 R9: once its control file is written, nothing writes into the folder of a package.</summary>
    [TestCase("")]
    [TestCase("below")]
    public async Task A_file_in_the_folder_of_a_package_is_refused(string below)
    {
        WrittenExtract.Small().Write(Folder);
        Directory.CreateDirectory(Path.Combine(Place, "package", below));
        await File.WriteAllTextAsync(Path.Combine(Place, "package", "control.json"), "{}\n");

        await IsNotTaken(Path.Combine(Place, "package", below, "profile.txt"), "folder of a package");
    }

    [Test]
    public async Task The_file_is_for_its_owner_alone()
    {
        await LinesOf(WrittenExtract.Small());

        if (!OperatingSystem.IsWindows())
        {
            Assert.That(File.GetUnixFileMode(ProfileFile), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite));
        }
    }

    [Test]
    public async Task The_same_records_in_two_folders_give_the_same_profile_and_it_names_neither_path()
    {
        await LinesOf(WrittenExtract.Small());
        var (second, again) = (WrittenExtract.Small().Write(Path.Combine(Place, "second")), Path.Combine(Place, "again.txt"));

        Assert.That(await Profile(second, again), Is.Zero, Error);

        var text = await File.ReadAllTextAsync(again);
        Assert.That(text, Is.EqualTo(await File.ReadAllTextAsync(ProfileFile)));
        Assert.That(text, Does.Not.Contain(Place).And.Not.Contain(Path.GetFileName(Place)));
    }

    private async Task IsNotTaken(string file, string why)
    {
        Assert.That(await Profile(file: file), Is.EqualTo(1));

        Assert.That(Error, Does.Contain(file).And.Contain(why));
        Assert.That(Output, Is.Empty);
    }

    private static string Hash(string file) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
}
