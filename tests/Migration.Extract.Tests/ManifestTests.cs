using System.Security.Cryptography;
using System.Text.Json;
using MyBank.FineractStandIn;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R22, R25, R26 and R29: the manifest, what the verb says, and that the same bank gives the same extract.</summary>
public sealed class ManifestTests : ExtractFixture
{
    private static readonly string[] DataFiles =
        ["accounts.jsonl", "customers.jsonl", "gl-accounts.jsonl", "identifiers.jsonl", "products.jsonl", "taxes.jsonl", "transactions.jsonl"];

    [Test]
    public async Task The_manifest_is_one_line_with_the_form_the_date_and_the_size_and_the_hash_of_each_file()
    {
        Fill();

        await IsMade();

        Assert.That(Directory.EnumerateFileSystemEntries(Folder).Select(Path.GetFileName), Is.EquivalentTo(DataFiles.Append("extract.json")));
        var files = DataFiles.Select(name => (name, bytes: File.ReadAllBytes(Path.Combine(Folder, name))))
            .Select(file => $$"""{"name":"{{file.name}}","bytes":{{file.bytes.Length}},"sha256":"{{Convert.ToHexStringLower(SHA256.HashData(file.bytes))}}"}""");
        Assert.That(
            System.Text.Encoding.UTF8.GetString(Manifest()),
            Is.EqualTo($$"""{"form":1,"asAt":"2026-12-05","files":[{{string.Join(',', files)}}]}""" + "\n"));
    }

    [Test]
    public async Task The_verb_writes_the_date_the_files_with_their_records_the_seconds_and_the_hash_of_the_manifest()
    {
        Fill();
        Bank.Before(request => request.Path == "/clients", () => Time.Advance(TimeSpan.FromSeconds(42.9)));

        await IsMade();

        Assert.That(OutputLines, Is.EqualTo(new[]
        {
            "as-at 2026-12-05",
            "accounts.jsonl 5",
            "customers.jsonl 3",
            "gl-accounts.jsonl 16",
            "identifiers.jsonl 2",
            "products.jsonl 2",
            "taxes.jsonl 1",
            "transactions.jsonl 11",
            "seconds 42",
            $"extract {Convert.ToHexStringLower(SHA256.HashData(Manifest()))}",
        }));
    }

    [Test]
    public async Task A_file_with_no_record_has_the_size_0_and_the_hash_of_nothing()
    {
        Bank.BusinessDate = SmallBank.Open;

        await IsMade();

        const string Nothing = "\"bytes\":0,\"sha256\":\"e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855\"}";
        var manifest = System.Text.Encoding.UTF8.GetString(Manifest());
        Assert.That(manifest, Does.Contain($"{{\"name\":\"identifiers.jsonl\",{Nothing}").And.Contain($"{{\"name\":\"transactions.jsonl\",{Nothing}"));
    }

    [Test]
    public async Task A_second_extract_a_year_later_is_the_same_byte_for_byte()
    {
        Fill();
        await IsMade();
        Time.Advance(TimeSpan.FromDays(365));

        var second = Path.Combine(Place, "second");
        Assert.That(await Extract(second), Is.EqualTo(0), Error.ToString());

        AssertSame(Folder, second);
    }

    [Test]
    public async Task The_same_bank_with_other_ids_and_opened_in_another_order_gives_the_same_extract()
    {
        Fill();
        await IsMade();
        await using var another = await StandIn.Start();
        SmallBank.Fill(another, firstId: 900_001, reversed: true);
        Variables[BaseUrl] = another.BaseAddress.AbsoluteUri;
        Variables[Password] = another.Password;

        var second = Path.Combine(Place, "second");
        Assert.That(await Extract(second), Is.EqualTo(0), Error.ToString());

        Assert.That(another.Requests, Is.Not.Empty);
        AssertSame(Folder, second);
    }

    [Test]
    public async Task No_file_holds_an_id_of_Fineracts_a_user_or_an_address()
    {
        Fill(firstId: 900_001);

        await IsMade();

        foreach (var file in Directory.EnumerateFiles(Folder))
        {
            var text = await File.ReadAllTextAsync(file);
            Assert.That(text, Does.Not.Contain("accountNo").And.Not.Contain("mifos").And.Not.Contain("\"id\"").And.Not.Contain("127.0.0.1").And.Not.Contain("localhost"), file);
            Assert.That(System.Text.RegularExpressions.Regex.IsMatch(text, "(?<![0-9a-f])9000[0-9]{2}(?![0-9a-f])"), Is.False, file);
        }
    }

    [Test]
    public async Task The_manifest_has_three_members_and_no_count_and_no_sum()
    {
        Fill();

        await IsMade();

        using var manifest = JsonDocument.Parse(Manifest());
        Assert.That(manifest.RootElement.EnumerateObject().Select(member => member.Name), Is.EqualTo(new[] { "form", "asAt", "files" }));
        Assert.That(
            manifest.RootElement.GetProperty("files").EnumerateArray().SelectMany(file => file.EnumerateObject()).Select(member => member.Name).Distinct(),
            Is.EqualTo(new[] { "name", "bytes", "sha256" }));
    }

    [Test]
    public async Task A_folder_that_cannot_be_made_fails_in_two_lines_and_no_extract_is_there()
    {
        Fill();
        var file = Path.Combine(Place, "notes.txt");
        await File.WriteAllTextAsync(file, "mine");

        Assert.That(await Extract(Path.Combine(file, "extract")), Is.EqualTo(1));

        Assert.That(Error.ToString().TrimEnd('\n').Split('\n'), Has.Length.EqualTo(2));
        Assert.That(Error.ToString(), Does.StartWith("extract failed: IOException: ").And.Contain(file).And.EndWith("A folder with no extract.json is not an extract.\n"));
        Assert.That(Output.ToString(), Is.Empty);
        Assert.That(await File.ReadAllTextAsync(file), Is.EqualTo("mine"));
    }

    private byte[] Manifest()
    {
        var path = Path.Combine(Folder, "extract.json");
        Assert.That(path, Does.Exist);
        return File.ReadAllBytes(path);
    }

    private static void AssertSame(string first, string second)
    {
        Assert.That(Directory.EnumerateFiles(second).Select(Path.GetFileName), Is.EquivalentTo(Directory.EnumerateFiles(first).Select(Path.GetFileName)));
        foreach (var file in Directory.EnumerateFiles(first))
        {
            Assert.That(File.ReadAllText(Path.Combine(second, Path.GetFileName(file))), Is.EqualTo(File.ReadAllText(file)), file);
        }
    }
}
