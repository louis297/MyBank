using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>
/// MG8 R15: the verb <c>figures</c>, which reads the second extract of a parallel run and writes the legacy figures: what the legacy bank did to each account in the
/// run, in the bank's words. The extract is the small one, as at 2027-01-04, and the package of the run was as at 2026-12-05.
/// </summary>
public sealed class FiguresVerbTests
{
    private const string Since = "2026-12-05";
    private const string NewYear = "2027-01-01";

    private WrittenExtract _extract = null!;
    private string _place = null!;
    private string _output = string.Empty;
    private string _error = string.Empty;

    private string Folder => Path.Combine(_place, "extract");

    private string Figures => Path.Combine(_place, "legacy-figures.jsonl");

    [SetUp]
    public void MakeAPlace()
    {
        _place = Directory.CreateTempSubdirectory("mybank-figures-").FullName;
        _extract = WrittenExtract.Small();
        _extract.AsAt = new DateOnly(2027, 1, 4);
    }

    [TearDown]
    public void RemoveIt() => Directory.Delete(_place, recursive: true);

    private async Task<int> Run(params string[] arguments)
    {
        await using var output = new StringWriter { NewLine = "\n" };
        await using var error = new StringWriter { NewLine = "\n" };
        var exit = await Verb.Run(arguments, _ => null, output, error, TimeProvider.System);
        (_output, _error) = (output.ToString(), error.ToString());
        return exit;
    }

    private static LegacySideVerb Verb
    {
        get
        {
            var verb = LegacySideVerb.All.SingleOrDefault(verb => verb.Name == "figures");
            Assert.That(verb, Is.Not.Null, "the legacy side offers the verb figures");
            return verb!;
        }
    }

    /// <summary>The lines of the legacy figures of the extract of the test, which are written.</summary>
    private async Task<string[]> Lines()
    {
        _extract.Write(Folder);
        Assert.That(await Run(Folder, Since, Figures), Is.Zero, _error);
        var text = await File.ReadAllTextAsync(Figures);
        Assert.That(text, Does.EndWith("\n"));
        return text.Split('\n')[..^1];
    }

    private async Task<string> LineOf(string account) => (await Lines()).Skip(1).Single(line => line.Contains($"\"{account}\"", StringComparison.Ordinal));

    /// <summary>The verb writes no file, exits with 1 and says each text.</summary>
    private async Task IsRefused(string since, params string[] named)
    {
        _extract.Write(Folder);
        Assert.That(await Run(Folder, since, Figures), Is.EqualTo(1));
        foreach (var text in named)
        {
            Assert.That(_error, Does.Contain(text));
        }

        Assert.That(_output, Is.Empty);
        Assert.That(Figures, Does.Not.Exist);
    }

    [Test]
    public async Task The_heading_names_the_form_the_two_dates_and_the_manifest_of_the_extract()
    {
        var lines = await Lines();

        var manifest = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(Folder, "extract.json"))));
        Assert.That(lines[0], Is.EqualTo($$"""{"form":1,"since":"2026-12-05","asAt":"2027-01-04","extract":"{{manifest}}"}"""));
        Assert.That(
            _output,
            Is.EqualTo($"since 2026-12-05\nas-at 2027-01-04\naccounts 4\nlegacy-figures {Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(Figures)))}\n"));
    }

    [Test]
    public async Task An_account_has_the_tax_of_before_and_each_date_after_since_with_its_interest_and_its_tax()
    {
        _extract.AddTransaction(WrittenExtract.Used, "interestPosting", "14.770000", NewYear);
        _extract.AddTransaction(WrittenExtract.Used, "withholdTax", "2.580000", NewYear);
        _extract.Account(WrittenExtract.Used)["accountBalance"] = "813.880000";

        Assert.That(
            await LineOf(WrittenExtract.Used),
            Is.EqualTo("""{"accountNumber":"99-0001-0000037-000","currency":"NZD","state":"open","balance":"813.88","onHold":"25","taxWithheldBefore":"0.47","payments":[{"date":"2027-01-01","interest":"14.77","tax":"2.58"}]}"""));
    }

    [Test]
    public async Task There_is_one_line_for_each_account_in_the_ordinal_order_of_the_numbers_whatever_its_state()
    {
        _extract.AddAccount("99-0001-0000061-000", WrittenExtract.First, status: "closed");
        _extract.AddAccount("99-0001-0000010-000", WrittenExtract.First, status: "submitted.and.pending.approval");

        var lines = (await Lines()).Skip(1).Select(line => JsonNode.Parse(line)!).ToList();

        Assert.That(
            lines.Select(line => $"{line["accountNumber"]} {line["state"]}"),
            Is.EqualTo(new[]
            {
                "99-0001-0000010-000 notOpened", "99-0001-0000037-000 open", "99-0001-0000037-001 open", "99-0001-0000045-000 open", "99-0001-0000053-000 open", "99-0001-0000061-000 closed",
            }));
        Assert.That(lines.Select(line => line["payments"]!.AsArray().Count), Is.All.Zero, "no account was paid after since");
    }

    [Test]
    public async Task Interest_of_zero_with_no_tax_is_a_payment_of_zero()
    {
        _extract.AddTransaction(WrittenExtract.Plain, "interestPosting", "0.000000", NewYear);

        Assert.That(await LineOf(WrittenExtract.Plain), Does.EndWith("""
            "taxWithheldBefore":"0","payments":[{"date":"2027-01-01","interest":"0","tax":"0"}]}
            """.Trim()));
    }

    /// <summary>LG6 R35: a posting that Fineract made anew stands beside the one that it reversed, with the same date.</summary>
    [Test]
    public async Task What_was_reversed_counts_nowhere()
    {
        _extract.AddTransaction(WrittenExtract.Used, "interestPosting", "38.000000", NewYear)["reversed"] = true;
        _extract.AddTransaction(WrittenExtract.Used, "withholdTax", "6.650000", NewYear)["reversed"] = true;
        _extract.AddTransaction(WrittenExtract.Used, "interestPosting", "28.000000", NewYear);
        _extract.AddTransaction(WrittenExtract.Used, "withholdTax", "4.900000", NewYear);
        _extract.AddTransaction(WrittenExtract.Used, "withholdTax", "9.990000", "2026-12-01")["reversed"] = true;
        _extract.AddTransaction(WrittenExtract.Plain, "interestPosting", "1.000000", NewYear)["reversed"] = true;

        var lines = await Lines();

        Assert.That(lines.Single(line => line.Contains(WrittenExtract.Used, StringComparison.Ordinal)), Does.EndWith("""
            "taxWithheldBefore":"0.47","payments":[{"date":"2027-01-01","interest":"28","tax":"4.9"}]}
            """.Trim()));
        Assert.That(lines.Single(line => line.Contains(WrittenExtract.Plain, StringComparison.Ordinal)), Does.EndWith("\"payments\":[]}"));
    }

    [Test]
    public async Task The_payments_are_in_the_order_of_their_dates_and_what_is_dated_on_since_is_before()
    {
        _extract.AddTransaction(WrittenExtract.Dollars, "interestPosting", "2.000000", NewYear);
        _extract.AddTransaction(WrittenExtract.Dollars, "interestPosting", "1.000000", "2026-12-20");
        _extract.AddTransaction(WrittenExtract.Dollars, "withholdTax", "0.350000", NewYear);
        _extract.AddTransaction(WrittenExtract.Dollars, "withholdTax", "0.100000", Since);

        Assert.That(await LineOf(WrittenExtract.Dollars), Does.EndWith("""
            "taxWithheldBefore":"0.1","payments":[{"date":"2026-12-20","interest":"1","tax":"0"},{"date":"2027-01-01","interest":"2","tax":"0.35"}]}
            """.Trim()));
    }

    [TestCase("accountBalance", "4919.204000")]
    [TestCase("savingsAmountOnHold", "25.005000")]
    public async Task A_figure_that_is_no_whole_number_of_minor_units_stops_the_verb_and_names_the_account(string member, string amount)
    {
        _extract.Account(WrittenExtract.Used)[member] = amount;

        await IsRefused(Since, WrittenExtract.Used, member);
    }

    [Test]
    public async Task A_state_and_a_kind_of_transaction_that_the_verb_does_not_know_stop_it_and_name_the_account()
    {
        _extract.Account(WrittenExtract.Plain)["status"] = "savingsAccountStatusType.rejected";
        await IsRefused(Since, WrittenExtract.Plain, "status");

        _extract.Account(WrittenExtract.Plain)["status"] = "savingsAccountStatusType.active";
        _extract.AddTransaction(WrittenExtract.Dollars, "feeDeduction", "1.000000");
        Directory.Delete(Folder, recursive: true);
        await IsRefused(Since, WrittenExtract.Dollars, "transactionType");
    }

    [TestCase("2027-01-04")]
    [TestCase("2027-01-05")]
    public async Task A_since_that_is_not_before_the_date_of_the_extract_is_refused_with_both_dates(string since) =>
        await IsRefused(since, since, "2027-01-04");

    [Test]
    public async Task A_file_that_exists_and_one_in_a_folder_that_may_hold_none_are_refused()
    {
        _extract.Write(Folder);
        Directory.CreateDirectory(Path.Combine(_place, "tree", ".git"));
        Directory.CreateDirectory(Path.Combine(_place, "package"));
        await File.WriteAllTextAsync(Path.Combine(_place, "package", "control.json"), "{}");
        await File.WriteAllTextAsync(Figures, "mine");

        foreach (var (file, why) in new[] { (Figures, "exists"), (Path.Combine(Folder, "figures"), "folder of an extract"), (Path.Combine(_place, "tree", "figures"), "working tree of git"), (Path.Combine(_place, "package", "figures"), "folder of a package") })
        {
            Assert.That(await Run(Folder, Since, file), Is.EqualTo(1), file);
            Assert.That(_error, Does.Contain(why));
        }

        Assert.That(await File.ReadAllTextAsync(Figures), Is.EqualTo("mine"));
    }

    [Test]
    public async Task An_extract_that_the_reader_refuses_refuses_the_verb_with_its_message()
    {
        _extract.Text["accounts.jsonl"] = text => text.Replace("\"currency\":\"NZD\",", string.Empty, StringComparison.Ordinal);

        await IsRefused(Since, "accounts.jsonl, line 1");
    }

    [Test]
    public async Task Two_runs_give_the_same_bytes_and_no_name_and_no_tax_number()
    {
        await Lines();
        var again = Path.Combine(_place, "again.jsonl");

        Assert.That(await Run(Folder, Since, again), Is.Zero, _error);

        var bytes = await File.ReadAllBytesAsync(Figures);
        Assert.That(await File.ReadAllBytesAsync(again), Is.EqualTo(bytes));
        Assert.That(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble), Is.False);
        foreach (var of in new[] { "David", "White", "Demo Corporate", "49091850", WrittenExtract.First })
        {
            Assert.That(Encoding.UTF8.GetString(bytes) + _output, Does.Not.Contain(of));
        }
    }

    [TestCase("The verb figures needs the folder of an extract, a date and a file.")]
    [TestCase("The verb figures needs the folder of an extract, a date and a file.", "extract", "2026-12-05")]
    [TestCase("5/12/2026 is no date, written yyyy-MM-dd.", "extract", "5/12/2026", "file")]
    [TestCase("One argument too many: fourth.", "extract", "2026-12-05", "file", "fourth")]
    public void Wrong_arguments_are_said_before_anything_is_read(string why, params string[] arguments)
    {
        Assert.That(Verb.WhatIsWrong(arguments), Is.EqualTo(why));
        Assert.That(Verb.Usage, Is.EqualTo("figures <extract> <since> <file>"));
    }
}
