using MyBank.Migration.Tests.Support;
using MyBank.Testing;

namespace MyBank.Migration.Tests;

/// <summary>MG5 R2 to R4: the arguments, the settings and the start-up check of the two verbs of the bank's side.</summary>
public sealed class BankSideTests : LoadFixture
{
    private const string Nowhere = "Server=tcp:nowhere.invalid,1433;Database=MyBank;User ID=mybank_core;Password=NotARealPassword1";

    [TestCase("The verb load needs the folder of a package.", "load")]
    [TestCase("One argument too many: second.", "load", "first", "second")]
    [TestCase("The verb reconcile needs the folder of a package and a file.", "reconcile")]
    [TestCase("The verb reconcile needs the folder of a package and a file.", "reconcile", "first")]
    [TestCase("One argument too many: third.", "reconcile", "first", "second", "third")]
    [TestCase("The verb forward needs the folder of a package and the folder of the plans.", "forward", "first")]
    [TestCase("One argument too many: third.", "forward", "first", "second", "third")]
    [TestCase("The verb compare needs the folder of a package, the folder of the plans, the file of the legacy figures and a file.", "compare", "first", "second", "third")]
    [TestCase("One argument too many: fifth.", "compare", "first", "second", "third", "fourth", "fifth")]
    public async Task Wrong_arguments_exit_with_2_and_name_every_verb(string why, params string[] arguments)
    {
        Assert.That(await Run(arguments), Is.EqualTo(2));

        Assert.That(ErrorLines[0], Is.EqualTo(why));
        Assert.That(ErrorLines[1], Is.EqualTo(
            "Usage: extract <folder> | profile <extract> <file> | package <extract> <control report> <batch number> <package> | figures <extract> <since> <file> | load <package> | reconcile <package> <file> | forward <package> <plans> | compare <package> <plans> <legacy figures> <file>"));
        Assert.That(Output, Is.Empty);
    }

    private static IEnumerable<TestCaseData> WrongSettings()
    {
        yield return Of("no core", "ConnectionStrings__Core", variables => variables.Remove("ConnectionStrings__Core"));
        yield return Of("a core of no connection string", "ConnectionStrings__Core", variables => variables["ConnectionStrings__Core"] = "NotARealPassword1");
        yield return Of("a core of another login", "ConnectionStrings__Core", variables => variables["ConnectionStrings__Core"] = Nowhere.Replace("mybank_core", "mybank_channels", StringComparison.Ordinal));
        yield return Of("a core with no password", "ConnectionStrings__Core", variables => variables["ConnectionStrings__Core"] = Nowhere.Replace("Password=NotARealPassword1", string.Empty, StringComparison.Ordinal));
        yield return Of("no time zone", "Bank__TimeZone", variables => variables.Remove("Bank__TimeZone"));
        yield return Of("a time zone that is none", "Bank__TimeZone", variables => variables["Bank__TimeZone"] = "Mars/Olympus");
        yield return Of("a start time that is none", "Core__Eod__StartTime", variables => variables["Core__Eod__StartTime"] = "25:00");
        yield return Of("no transit account", "Migration__TransitAccounts__", variables => { variables.Remove("Migration__TransitAccounts__NZD"); variables.Remove("Migration__TransitAccounts__USD"); });
        yield return Of("a transit account of nzd", "Migration__TransitAccounts__nzd", variables => variables["Migration__TransitAccounts__nzd"] = "1090-NZD");
        yield return Of("a transit account that is none", "Migration__TransitAccounts__NZD", variables => variables["Migration__TransitAccounts__NZD"] = "1090 nzd");
        yield return Of("the owner", "ConnectionStrings__Owner", variables => variables["ConnectionStrings__Owner"] = Nowhere);
        yield return Of("an administrator", "ConnectionStrings__Admin", variables => variables["ConnectionStrings__Admin"] = Nowhere);

        static TestCaseData Of(string name, string variable, Action<Dictionary<string, string?>> change) => new TestCaseData(change, variable).SetArgDisplayNames(name);
    }

    /// <summary>R3: the server does not exist and neither does the package, so a verb that went on would say so and exit with 1.</summary>
    [TestCaseSource(nameof(WrongSettings))]
    public async Task A_wrong_setting_exits_with_2_and_is_named_without_its_value(Action<Dictionary<string, string?>> change, string variable)
    {
        Variables["ConnectionStrings__Core"] = Nowhere;
        change(Variables);

        foreach (var arguments in new[] { new[] { "load", Folder }, ["reconcile", Folder, Path.Combine(Place, "report.txt")] })
        {
            Assert.That(await Run(arguments), Is.EqualTo(2), Error);
            Assert.That(ErrorLines, Has.Length.EqualTo(1).And.All.StartsWith(variable));
            foreach (var value in new[] { "NotARealPassword1", "nowhere", "Mars", "25:00", "1090 nzd", "mybank_channels" })
            {
                Assert.That(Error, Does.Not.Contain(value));
            }

            Assert.That(Output, Is.Empty);
        }
    }

    [Test]
    public async Task Every_wrong_setting_is_named_at_once()
    {
        Variables["Migration__TransitAccounts__NZD"] = string.Empty;
        Variables["Bank__TimeZone"] = null;

        Assert.That(await Run("load", Folder), Is.EqualTo(2));

        Assert.That(ErrorLines.Select(line => line.Split(':')[0]), Is.EqualTo(new[] { "ConnectionStrings__Core", "Bank__TimeZone", "Migration__TransitAccounts__NZD" }));
    }

    [TestCase("DELETE FROM dbo.SchemaJournal WHERE Number = (SELECT MAX(Number) FROM dbo.SchemaJournal)", "0034_feed_backend_and_carry_overs.sql")]
    [TestCase("INSERT INTO dbo.SchemaJournal (Number, Name, Hash, AppliedAt) SELECT Number + 1, N'0099_more.sql', Hash, AppliedAt FROM dbo.SchemaJournal WHERE Number = (SELECT MAX(Number) FROM dbo.SchemaJournal)", "0099_more.sql")]
    public async Task On_a_database_of_another_build_each_verb_exits_with_1_and_reads_no_package(string change, string script)
    {
        await Make();
        await Rows(Database.Owner, change);

        foreach (var arguments in new[] { new[] { "load", Folder }, ["reconcile", Folder, Path.Combine(Place, "report.txt")] })
        {
            Assert.That(await Run(arguments), Is.EqualTo(1));
            Assert.That(ErrorLines, Has.Length.EqualTo(1).And.All.Contains(script));
            Assert.That(Error, Does.Not.Contain(Folder), "the package is not there, and nobody looked for it");
        }
    }

    [Test]
    public async Task A_server_that_does_not_answer_exits_with_1()
    {
        Variables["ConnectionStrings__Core"] = "Server=tcp:127.0.0.1,1;Database=MyBank;User ID=mybank_core;Password=NotARealPassword1;Connect Timeout=2;TrustServerCertificate=true";

        Assert.That(await Run("load", Folder), Is.EqualTo(1));

        Assert.That(Error, Does.Contain("mybank_core").And.Not.Contain("NotARealPassword1"));
    }

    [Test]
    public async Task As_the_module_login_of_the_core_each_verb_goes_on_to_read_the_package()
    {
        await Make();

        foreach (var arguments in new[] { new[] { "load", Folder }, ["reconcile", Folder, Path.Combine(Place, "report.txt")] })
        {
            Assert.That(await Run(arguments), Is.EqualTo(1));
            Assert.That(Error, Does.Contain(Folder), "there is no package");
        }
    }

    /// <summary>R5 and R13: a package that is not what its control file says is refused before anything is written.</summary>
    [Test]
    public async Task A_load_of_a_package_with_one_byte_changed_writes_nothing()
    {
        await Make();
        var folder = SmallPackage.Write().Write(Folder);
        var file = Path.Combine(folder, "accounts.jsonl");
        await File.WriteAllTextAsync(file, (await File.ReadAllTextAsync(file)).Replace("801.69", "801.68", StringComparison.Ordinal));

        Assert.That(await Run("load", folder), Is.EqualTo(1));

        Assert.That(Error, Does.Contain("accounts.jsonl"));
        Assert.That(await Counts(), Is.EqualTo("0 0 0 0"));
    }
}
