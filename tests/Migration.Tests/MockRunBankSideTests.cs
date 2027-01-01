using Microsoft.Data.SqlClient;
using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG7 R3, R4, R6 and R13: the load and the reconciliation, the order of all eight parts, a run that begins at a later part, and what a mock run does not do.</summary>
public sealed class MockRunBankSideTests : MockRunFixture
{
    /// <summary>The calls that each part makes when nothing goes wrong, in their order.</summary>
    private static readonly Dictionary<string, string[]> CallsOf = new(StringComparer.Ordinal)
    {
        ["report"] = ["report"],
        ["extract"] = ["extract"],
        ["profile"] = ["profile"],
        ["package"] = ["package"],
        ["reset"] =
        [
            "stop-bank-worker", "stop-bank-api", "alive-bank-api", "alive-bank-worker", "reset", "start-bank-api", "start-bank-worker", "health-bank-api", "health-bank-worker",
        ],
        ["reference-data"] =
        [
            "first-business-date",
            .. Enumerable.Repeat(Enumerable.Repeat("gl-accounts", 7).Prepend("ledger-currencies"), 2).SelectMany(keys => keys),
            .. Enumerable.Repeat("products", 5),
        ],
        ["load"] = ["load"],
        ["reconcile"] = ["reconcile"],
    };

    [Test]
    public async Task The_eight_parts_are_carried_out_in_their_order([Values("", "from=report")] string word)
    {
        var said = await (word.Length == 0 ? Run() : Run(word));

        Assert.That(said.Exit, Is.Zero, said.Error);
        Assert.That(Called(), Is.EqualTo(new[] { "build-bank", "build-legacy" }.Concat(Parts.SelectMany(part => CallsOf[part]))));
        Assert.That(Tools.Events().Select(its => its.Event).Chunk(2), Is.All.EqualTo(new[] { "begin", "end" }), "no call begins before the one before it ended");
        Assert.That(
            Directory.EnumerateFileSystemEntries(Folder).Select(Path.GetFileName),
            Is.EquivalentTo(new[] { "control-report.txt", "extract", "profile.txt", "package", "reconciliation.txt", "mock-run.log" }));
    }

    [TestCase("extract", "control-report.txt")]
    [TestCase("profile", "control-report.txt", "extract")]
    [TestCase("package", "control-report.txt", "extract", "profile.txt")]
    [TestCase("reset", "package", "profile.txt")]
    [TestCase("reference-data", "package")]
    [TestCase("load", "package")]
    [TestCase("reconcile", "package")]
    public async Task A_run_begins_at_a_later_part_and_leaves_what_it_finds(string part, params string[] held)
    {
        Holds([.. held, "mock-run.log"]);
        var before = Contents();

        var said = await Run($"from={part}");

        Assert.That(said.Exit, Is.Zero, said.Error);
        Assert.That(Called(), Is.EqualTo(Parts.SkipWhile(its => its != part).SelectMany(its => CallsOf[its]).Prepend("build-bank")));
        var after = Contents();
        foreach (var (name, text) in before)
        {
            Assert.That(after, Does.ContainKey(name));
            Assert.That(after[name], name == "mock-run.log" ? Does.StartWith(text).And.Length.GreaterThan(text.Length) : Is.EqualTo(text), name);
        }
    }

    [Test]
    public async Task The_load_and_the_reconciliation_are_given_the_package()
    {
        await Run();

        Assert.That(Tools.The("load").Arguments, Is.EqualTo(new[] { "run", "--no-build", "--project", "src/Migration", "--", "load", $"{Folder}/package" }));
        Assert.That(
            Tools.The("reconcile").Arguments,
            Is.EqualTo(new[] { "run", "--no-build", "--project", "src/Migration", "--", "reconcile", $"{Folder}/package", $"{Folder}/reconciliation.txt" }));
    }

    [Test]
    public async Task Both_are_given_the_settings_of_the_local_bank_and_no_other([Values("load", "reconcile")] string verb)
    {
        foreach (var name in new[]
        {
            "ConnectionStrings__Admin", "ConnectionStrings__Owner", "ConnectionStrings__Core", "ConnectionStrings__Channels", "ConnectionStrings__Payments", "Core__Eod__StartTime",
            "Bank__TimeZone", "Migration__TransitAccounts__NZD", "Migration__TransitAccounts__EUR", "Fineract__User",
        })
        {
            Variables[name] = "of whoever runs the script";
        }

        await Run();

        var given = Tools.The(verb).Variables;
        Assert.That(given.Keys, Is.EquivalentTo(new[] { "ConnectionStrings__Core", "Bank__TimeZone", "Migration__TransitAccounts__NZD", "Migration__TransitAccounts__USD" }));
        Assert.That(
            (given["Bank__TimeZone"], given["Migration__TransitAccounts__NZD"], given["Migration__TransitAccounts__USD"]), Is.EqualTo(("Pacific/Auckland", "1090-NZD", "1090-USD")));
        var core = new SqlConnectionStringBuilder(given["ConnectionStrings__Core"]);
        Assert.That((core.DataSource, core.InitialCatalog, core.UserID, core.Password), Is.EqualTo(("127.0.0.1,14433", "MyBank", "mybank_core", Tools.Secrets["mybank-core-password"])));
    }

    [Test]
    public async Task A_mock_run_only_reads_the_legacy_bank_asks_the_core_for_its_reference_data_alone_and_reaches_no_other_machine()
    {
        var said = await Run();

        Assert.That(said.Exit, Is.Zero, said.Error);
        Assert.That(Tools.Calls.Where(call => call.Arguments.Contains("legacy/src/Tooling")).Select(call => string.Join(' ', call.AfterTheDashes)), Is.EqualTo(new[] { "report" }));
        Assert.That(
            Tools.Calls.Where(call => call.Method == "POST").Select(call => new Uri(call.Url).AbsolutePath).Distinct(),
            Is.EquivalentTo(new[] { "/operator/core/first-business-date", "/operator/core/ledger-currencies", "/operator/core/gl-accounts", "/operator/core/products" }));
        Assert.That(Tools.Calls.Where(call => call.Tool == "curl").Select(call => new Uri(call.Url).Host).Distinct(), Is.EqualTo(new[] { "127.0.0.1" }));
        Assert.That(
            Tools.Calls.SelectMany(call => call.Variables).Where(variable => variable.Key.StartsWith("ConnectionStrings__", StringComparison.Ordinal)).Select(variable => variable.Value),
            Is.Not.Empty.And.All.StartsWith("Server=127.0.0.1,14433;Database=MyBank;"));
        Assert.That(new Uri(Tools.The("extract").Variables["Fineract__BaseUrl"]).Host, Is.EqualTo("127.0.0.1"));
    }

    /// <summary>The calls after those that look for what the run needs: the build is the first.</summary>
    private IEnumerable<string> Called() => Tools.Keys.SkipWhile(key => key != "build-bank");

    private Dictionary<string, string> Contents() =>
        Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories).ToDictionary(file => Path.GetRelativePath(Folder, file), File.ReadAllText);
}
