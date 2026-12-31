using System.Text.Json.Nodes;
using MyBank.FineractStandIn;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>
/// MG9 R1, R4, R9, R17 and R24: a package as a whole: its files, the control file, what the verb says of it, that the same input gives
/// the same bytes, and that nothing of the extract is set against the control report.
/// </summary>
public sealed class ControlFileTests : PackageFixture
{
    private static readonly string[] Files = ["accounts.jsonl", "cleansing.txt", "control.json", "customers.jsonl", "gl-balances.jsonl", "products.jsonl"];

    private string ControlFile => Path.Combine(Folder, "control.json");

    [Test]
    public async Task The_verb_says_the_date_the_batch_the_records_of_each_file_and_the_hash_that_names_the_package()
    {
        Write();

        Assert.That(await Package(), Is.Zero, Error);

        Assert.That(Error, Is.Empty);
        Assert.That(Output, Is.EqualTo(
            $"as-at 2026-12-05\nbatch 1\naccounts.jsonl 4\ncustomers.jsonl 3\ngl-balances.jsonl 4\nproducts.jsonl 2\nnamed 0\npackage {Hash(ControlFile)}\n"));
    }

    [Test]
    public async Task The_verb_says_how_many_records_the_cleansing_rules_named()
    {
        var extract = WrittenExtract.Small();
        extract.AddAccount("99-0001-0000061-000", WrittenExtract.First, status: "closed");
        extract.AddPerson("C000007", "Tom", "Black");
        Write(extract);

        Assert.That(await Package(), Is.Zero, Error);

        Assert.That(Output, Does.Contain("\nnamed 2\n"));
    }

    [Test]
    public async Task A_package_has_six_files_for_their_owner_alone()
    {
        Write();
        Directory.CreateDirectory(Folder);

        Assert.That(await Package(), Is.Zero, Error);

        Assert.That(Directory.EnumerateFileSystemEntries(Folder).Select(Path.GetFileName).Order(StringComparer.Ordinal), Is.EqualTo(Files));
        if (!OperatingSystem.IsWindows())
        {
            Assert.That(Directory.EnumerateFiles(Folder).Select(File.GetUnixFileMode).Distinct(), Is.EqualTo(new[] { UnixFileMode.UserRead | UnixFileMode.UserWrite }));
        }
    }

    [Test]
    public async Task The_control_file_is_one_line_with_the_members_of_its_table()
    {
        Write();
        Assert.That(await Package(batchNumber: "42"), Is.Zero, Error);

        var line = LinesOf("control.json").Single();
        var control = JsonNode.Parse(line)!.AsObject();

        Assert.That(control.Select(member => member.Key), Is.EqualTo(new[] { "form", "batchNumber", "asAt", "extract", "controlReport", "files", "controlTotals" }));
        Assert.That(line, Does.StartWith($$"""{"form":2,"batchNumber":42,"asAt":"2026-12-05","extract":"{{Hash(Path.Combine(ExtractFolder, "extract.json"))}}","controlReport":"{{Hash(ReportFile)}}","files":[{"""));
        Assert.That(
            control["files"]!.AsArray().Select(file => file!.ToJsonString()),
            Is.EqualTo(Files.Where(name => name != "control.json").Select(name =>
                $$"""{"name":"{{name}}","bytes":{{new FileInfo(Path.Combine(Folder, name)).Length}},"sha256":"{{Hash(Path.Combine(Folder, name))}}"}""")));
    }

    /// <summary>R22: a figure is the report's text, whatever was extracted.</summary>
    [Test]
    public async Task The_control_file_holds_the_control_totals_with_the_digits_of_the_report()
    {
        var report = WrittenReport.Small();
        report.Balances["NZD"] = 3942377.215m;
        report.Movements["NZD"] = 2051.69m;
        report.Blocked["blockCredit"] = 1;
        Write(report: report);
        Assert.That(await Package(), Is.Zero, Error);

        var totals = Control()["controlTotals"]!.AsObject();

        Assert.That(
            totals.Select(member => member.Key),
            Is.EqualTo(new[] { "customers", "taxNumbersHeld", "accounts", "accountsInUse", "blocks", "balances", "onHold", "interestNotPosted", "glBalances", "trialBalance" }));
        Assert.That(totals["balances"]!.ToJsonString(), Is.EqualTo("""[{"currency":"NZD","accounts":3,"amount":"3942377.215"},{"currency":"USD","accounts":1,"amount":"500.00"}]"""));
        Assert.That(totals["blocks"]!.ToJsonString(), Is.EqualTo("""[{"blocks":"credits","count":1}]"""));
        Assert.That((string?)totals["customers"]!["sha256"], Is.EqualTo(WrittenReport.CustomerNumbers));
    }

    [Test]
    public async Task The_same_extract_report_and_batch_number_give_the_same_bytes_wherever_they_lie()
    {
        Write();
        Assert.That(await Package(), Is.Zero, Error);
        var output = Output;
        var (extract, report, again) = (WrittenExtract.Small().Write(Path.Combine(Place, "another")), WrittenReport.Small().Write(Path.Combine(Place, "another.txt")), Path.Combine(Place, "again"));

        Assert.That(await Package(again, extract: extract, report: report), Is.Zero, Error);

        Assert.That(Files.Select(name => Hash(Path.Combine(again, name))), Is.EqualTo(Files.Select(name => Hash(Path.Combine(Folder, name)))));
        Assert.That(Output, Is.EqualTo(output));
    }

    [Test]
    public async Task Another_batch_number_changes_the_control_file_alone()
    {
        Write();
        Assert.That(await Package(), Is.Zero, Error);
        var again = Path.Combine(Place, "again");

        Assert.That(await Package(again, "2"), Is.Zero, Error);

        Assert.That(Files.Where(name => Hash(Path.Combine(again, name)) != Hash(Path.Combine(Folder, name))), Is.EqualTo(new[] { "control.json" }));
    }

    [Test]
    public async Task No_file_and_neither_output_holds_a_path_or_a_line_of_the_control_report()
    {
        Write();
        Assert.That(await Package(), Is.Zero, Error);

        var texts = Files.Select(name => File.ReadAllText(Path.Combine(Folder, name))).Append(Output).Append(Error).ToList();
        Assert.That(texts.Where(text => text.Contains(Path.GetFileName(Place), StringComparison.Ordinal)), Is.Empty);
        Assert.That(WrittenReport.Small().Lines().Skip(2).Where(line => texts.Any(text => text.Contains(line, StringComparison.Ordinal))), Is.Empty);
    }

    [TestCase("")]
    [TestCase("below")]
    public async Task Nothing_is_written_into_the_folder_of_a_package(string below)
    {
        Write();
        Assert.That(await Package(), Is.Zero, Error);
        var before = Held(Folder);

        Assert.That(await Package(Path.Combine(Folder, below)), Is.EqualTo(1));

        Assert.That(Error, Does.Contain("folder of a package"));
        Assert.That(Held(Folder), Is.EqualTo(before));
    }

    [Test]
    public async Task An_extract_that_the_verb_extract_wrote_is_packaged()
    {
        await using var bank = await StandIn.Start();
        SmallBank.Fill(bank, withPassport: false);
        await ExtractedBank.Write(bank, ExtractFolder);
        new WrittenReport
        {
            Customers = { ["entity active"] = 1, ["person active"] = 2 },
            TaxNumbers = 1,
            Accounts = { ["SNZD NZD active"] = 2, ["SNZD NZD closed"] = 1, ["SNZD NZD submitted.and.pending.approval"] = 1, ["SUSD USD active"] = 1 },
            Blocked = { ["blockDebit"] = 1 },
            Balances = { ["NZD"] = 801.69m, ["USD"] = 500m },
            OnHold = { ["NZD"] = (1, 25m) },
            InterestAsAt = { ["NZD 2026-11-20"] = (1, 4.43m), ["NZD 2026-12-05"] = (1, 0.40m), ["NZD none"] = (2, 0), ["USD 2026-12-05"] = (1, 0.85m) },
            Gl = { ["1010-NZD"] = 799.5m, ["2010-NZD"] = 801.69m, ["2030-NZD"] = 0.47m, ["5010-NZD"] = 2.66m, ["1010-USD"] = 500m, ["2010-USD"] = 500m },
        }.Write(ReportFile);

        Assert.That(await Package(), Is.Zero, Error);

        Assert.That(Output, Does.Contain("\naccounts.jsonl 3\ncustomers.jsonl 3\ngl-balances.jsonl 4\nproducts.jsonl 2\nnamed 5\n"));
        Assert.That(LinesOf("cleansing.txt").Where(line => line.StartsWith("named", StringComparison.Ordinal)), Is.EqualTo(new[]
        {
            $"named CR2 {SmallBank.PaidOut} NZD 4.43 2026-11-20", $"named CR4 {SmallBank.Applied} NZD", "named CR9 C000002", "named CR10 C000001 none", "named CR10 C000003 none",
        }));
    }

    /// <summary>R24: a report whose own sums hold makes a package with any extract of its date. The reconciliation finds what does not agree.</summary>
    [Test]
    public async Task A_control_report_that_says_other_figures_than_the_extract_is_taken_and_its_figures_are_the_totals()
    {
        var report = WrittenReport.Small();
        report.Customers["person active"] = 4;
        report.Accounts["SNZD NZD active"] = 9;
        (report.Balances["NZD"], report.Gl["2010-NZD"], report.Gl["1010-NZD"]) = (5000m, 5000m, 4997.81m);
        Write(report: report);

        Assert.That(await Package(), Is.Zero, Error);

        var totals = Control()["controlTotals"]!;
        Assert.That(((int?)totals["customers"]!["count"], (int?)totals["accounts"]!["count"], (string?)totals["balances"]![0]!["amount"]), Is.EqualTo((5, 10, "5000.00")));
    }

    [Test]
    public async Task An_extract_that_lacks_an_account_that_the_control_report_counts_makes_a_package()
    {
        var report = WrittenReport.Small();
        report.Accounts["SNZD NZD closed"] = 1;
        Write(report: report);

        Assert.That(await Package(), Is.Zero, Error);

        Assert.That((int?)Control()["controlTotals"]!["accounts"]!["count"], Is.EqualTo(5));
    }

    private JsonObject Control() => JsonNode.Parse(LinesOf("control.json").Single())!.AsObject();
}
