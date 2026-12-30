using System.Text.Json.Nodes;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG2 R2: the one reader of an extract, and everything that it refuses. No refusal holds the text of a line (R8).</summary>
public sealed class ExtractReadingTests : ProfileFixture
{
    [Test]
    public async Task A_folder_with_no_manifest_is_refused_and_so_is_one_that_is_not_there()
    {
        await IsRefused("extract.json");

        WrittenExtract.Small().Write(Folder);
        File.Delete(Path.Combine(Folder, "extract.json"));
        await IsRefused("extract.json");
    }

    private static IEnumerable<TestCaseData> Manifests()
    {
        static TestCaseData Of(string name, Action<JsonObject> change) => new TestCaseData(change).SetArgDisplayNames(name);
        yield return Of("the form 2", manifest => manifest["form"] = 2);
        yield return Of("no form", manifest => manifest.Remove("form"));
        yield return Of("no date", manifest => manifest["asAt"] = "05/12/2026");
        yield return Of("six files", manifest => manifest["files"]!.AsArray().RemoveAt(3));
        yield return Of("an eighth file", manifest => manifest["files"]!.AsArray().Add(new JsonObject { ["name"] = "notes.jsonl", ["bytes"] = 0, ["sha256"] = new string('0', 64) }));
        yield return Of("one file twice", manifest => manifest["files"]![6]!["name"] = "taxes.jsonl");
        yield return Of("files that are no list", manifest => manifest["files"] = "seven");
    }

    [TestCaseSource(nameof(Manifests))]
    public async Task A_manifest_that_is_not_one_of_the_form_1_is_refused(Action<JsonObject> change)
    {
        var extract = WrittenExtract.Small();
        extract.Manifest = change;

        await IsRefused(extract, "extract.json");
    }

    [Test]
    public async Task A_manifest_that_is_no_JSON_is_refused()
    {
        WrittenExtract.Small().Write(Folder);
        await File.WriteAllTextAsync(Path.Combine(Folder, "extract.json"), "Zebra\n");

        await IsRefused("extract.json");

        Assert.That(Error, Does.Not.Contain("Zebra"));
    }

    [Test]
    public async Task A_data_file_that_is_missing_is_refused()
    {
        WrittenExtract.Small().Write(Folder);
        File.Delete(Path.Combine(Folder, "taxes.jsonl"));

        await IsRefused("taxes.jsonl");
    }

    [Test]
    public async Task A_data_file_with_one_byte_changed_is_refused()
    {
        var file = Path.Combine(WrittenExtract.Small().Write(Folder), "accounts.jsonl");
        await File.WriteAllTextAsync(file, (await File.ReadAllTextAsync(file)).Replace("801.69", "901.69"));

        await IsRefused("accounts.jsonl", "SHA-256");
    }

    [Test]
    public async Task A_data_file_with_a_line_added_is_refused_by_its_size()
    {
        var file = Path.Combine(WrittenExtract.Small().Write(Folder), "customers.jsonl");
        await File.AppendAllTextAsync(file, (await File.ReadAllLinesAsync(file))[0] + "\n");

        await IsRefused("customers.jsonl", "bytes");
    }

    private static IEnumerable<TestCaseData> Lines()
    {
        static TestCaseData Of(string name, string file, Func<string, string> change) => new TestCaseData(file, change).SetArgDisplayNames(name);
        yield return Of("no JSON", "customers.jsonl", _ => "David White");
        yield return Of("an array", "customers.jsonl", _ => "[]");
        yield return Of("nothing", "customers.jsonl", _ => string.Empty);
        yield return Of("two objects", "customers.jsonl", line => line + line);
        yield return Of("a member missing", "customers.jsonl", line => line.Replace("\"fullname\":null,", string.Empty));
        yield return Of("a member too many", "customers.jsonl", line => line.Replace("}", ",\"accountNo\":\"000000001\"}"));
        yield return Of("a member twice", "customers.jsonl", line => line.Replace("\"fullname\":null,", "\"fullname\":null,\"fullname\":null,"));
        yield return Of("two members in another order", "customers.jsonl", line => line.Replace("\"lastname\":\"Brown\",\"fullname\":null", "\"fullname\":null,\"lastname\":\"Brown\""));
        yield return Of("a text that is null and may not be", "customers.jsonl", line => line.Replace("\"clientStatusType.active\"", "null"));
        yield return Of("a text that is a number", "customers.jsonl", line => line.Replace("\"Brown\"", "7"));
        yield return Of("half of a character", "customers.jsonl", line => line.Replace("\"Brown\"", "\"\\ud834\""));
        yield return Of("a date in another form", "customers.jsonl", line => line.Replace("\"activationDate\":\"2026-11-01\"", "\"activationDate\":\"05/12/2026\""));
        yield return Of("a day that is none", "customers.jsonl", line => line.Replace("\"activationDate\":\"2026-11-01\"", "\"activationDate\":\"2026-02-30\""));
        yield return Of("an amount that is a number", "accounts.jsonl", line => line.Replace("\"500.000000\"", "500.000000"));
        yield return Of("an amount with an exponent", "accounts.jsonl", line => line.Replace("\"500.000000\"", "\"5E2\""));
        yield return Of("an amount that ends with its point", "accounts.jsonl", line => line.Replace("\"500.000000\"", "\"500.\""));
        yield return Of("an amount with more digits than are kept", "accounts.jsonl", line => line.Replace("\"500.000000\"", "\"500.0000000000000000000000000001\""));
        yield return Of("an amount that is null and may not be", "accounts.jsonl", line => line.Replace("\"1.825000\"", "null"));
        yield return Of("true or false as a text", "transactions.jsonl", line => line.Replace("\"reversed\":false", "\"reversed\":\"false\""));
        yield return Of("a hold that does not say whether it was released", "transactions.jsonl", line => line.Replace("\"savingsAccountTransactionType.withdrawal\"", "\"savingsAccountTransactionType.onHold\""));
        yield return Of("a whole number that has a fraction", "products.jsonl", line => line.Replace("\"decimalPlaces\":2", "\"decimalPlaces\":2.5"));
        yield return Of("a mapping that is no text", "products.jsonl", line => line.Replace("\"2010-USD\"", "2010"));
    }

    /// <summary>The second line of the file is changed, and the manifest agrees with it.</summary>
    [TestCaseSource(nameof(Lines))]
    public async Task A_line_that_is_no_record_of_its_table_is_refused_by_its_number(string file, Func<string, string> change)
    {
        var extract = WrittenExtract.Small();
        extract.Text[file] = text =>
        {
            var lines = text.Split('\n');
            var changed = change(lines[1]);
            Assert.That(changed, Is.Not.EqualTo(lines[1]), "the test changes the line");
            lines[1] = changed;
            return string.Join('\n', lines);
        };

        await IsRefused(extract, file, "line 2");

        Assert.That(Error, Does.Not.Contain("White").And.Not.Contain("Brown").And.Not.Contain("000000001"));
    }

    [Test]
    public async Task A_last_line_with_no_line_feed_is_refused()
    {
        var extract = WrittenExtract.Small();
        extract.Text["taxes.jsonl"] = text => text.TrimEnd('\n');

        await IsRefused(extract, "taxes.jsonl", "line 2");
    }

    [Test]
    public async Task A_mark_at_the_beginning_of_a_file_is_refused()
    {
        var extract = WrittenExtract.Small();
        extract.Text["taxes.jsonl"] = text => "\ufeff" + text;

        await IsRefused(extract, "taxes.jsonl", "line 1");
    }

    private static IEnumerable<TestCaseData> Agreements()
    {
        static TestCaseData Of(string name, string file, Action<WrittenExtract> change) => new TestCaseData(file, change).SetArgDisplayNames(name);
        yield return Of("a customer with no key", "customers.jsonl", extract => extract.AddPerson(string.Empty, "Tom", "Black"));
        yield return Of("two accounts with one key", "accounts.jsonl", extract => extract.AddAccount(WrittenExtract.Plain, WrittenExtract.Second));
        yield return Of("two customers with one key", "customers.jsonl", extract => extract.AddPerson(WrittenExtract.First, "Tom", "Black"));
        yield return Of("two GL accounts with one key", "gl-accounts.jsonl", extract => extract.GlAccount("2010-USD")["glCode"] = "2010-NZD");
        yield return Of("two products with one key", "products.jsonl", extract => extract.Records["products.jsonl"].Add(extract.Product("SNZD").DeepClone().AsObject()));
        yield return Of("an identifier of nobody", "identifiers.jsonl", extract => extract.AddIdentifier("C000009", "49091850"));
        yield return Of("an account of nobody", "accounts.jsonl", extract => extract.AddAccount("99-0001-0000010-000", "C000009"));
        yield return Of("an account on no product", "accounts.jsonl", extract => extract.AddAccount("99-0001-0000010-000", WrittenExtract.First)["product"] = "TNZD");
        yield return Of("a transaction of no account", "transactions.jsonl", extract => extract.AddTransaction("99-0001-0000010-000", "deposit", "1.00"));
    }

    [TestCaseSource(nameof(Agreements))]
    public async Task Records_that_do_not_agree_are_refused(string file, Action<WrittenExtract> change)
    {
        var extract = WrittenExtract.Small();
        change(extract);

        await IsRefused(extract, file, "line ");

        Assert.That(Error, Does.Not.Contain("Tom").And.Not.Contain("49091850"));
    }

    [Test]
    public async Task A_refusal_of_a_line_holds_neither_a_name_nor_a_tax_number()
    {
        var extract = WrittenExtract.Small();
        extract.Customer(WrittenExtract.First)["displayName"] = "Zoë O'Neil";
        extract.Customer(WrittenExtract.First)["legalForm"] = 7;
        await IsRefused(extract, "customers.jsonl", "line 1", "legalForm");
        Assert.That(Error, Does.Not.Contain("Zoë").And.Not.Contain("Neil"));

        var another = WrittenExtract.Small();
        another.TaxNumberOf(WrittenExtract.First)["status"] = 7;
        await IsRefused(another, "identifiers.jsonl", "line 1", "status");
        Assert.That(Error, Does.Not.Contain("49091850"));
    }

    [Test]
    public async Task A_file_with_no_record_is_read()
    {
        var lines = await LinesOf(WrittenExtract.Small().WithNobody());

        Assert.That(lines, Does.Contain("records customers.jsonl 0").And.Contain("records transactions.jsonl 0"));
    }
}
