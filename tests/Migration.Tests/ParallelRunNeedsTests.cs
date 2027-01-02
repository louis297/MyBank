using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG8 R2, R5, R7 and R9: the command line of <c>parallel-run.sh</c>, what it looks for before its first part, and the folder that it takes.</summary>
public sealed class ParallelRunNeedsTests : ParallelRunFixture
{
    // ---- R2: the command line ----

    [TestCase]
    [TestCase("mock", "a folder")]
    [TestCase("", "a folder", LastDate)]
    [TestCase("mock", "", LastDate)]
    [TestCase("mock", "a folder", "yesterday")]
    [TestCase("mock", "a folder", "2027-02-29")]
    [TestCase("mock", "a folder", "2027-1-4")]
    [TestCase("mock", "a folder", LastDate, "from=transform")]
    [TestCase("mock", "a folder", LastDate, "from=")]
    [TestCase("mock", "a folder", LastDate, "migration", "from=legacy")]
    [TestCase("mock", "from=legacy", LastDate)]
    [TestCase("from=legacy", "a folder", LastDate)]
    public async Task Wrong_arguments_give_the_usage_and_nothing_is_called(params string[] arguments)
    {
        var said = await RunWith(arguments);

        Assert.That(said.Exit, Is.EqualTo(2));
        Assert.That(said.Output, Is.Empty);
        Assert.That(said.Error, Does.Contain("./parallel-run.sh <mock run> <folder> <last date> [from=<part>] [<input word>...]"));
        foreach (var part in Parts)
        {
            Assert.That(said.Error, Does.Contain(part));
        }

        Assert.That(Tools.Calls, Is.Empty);
        Assert.That(Path.Exists(Path.Combine(Place, "a folder")), Is.False);
    }

    // ---- R5: what it needs ----

    /// <summary>Runs the script, which is refused, and gives the lines that say why. It has called no dotnet and written nothing.</summary>
    private async Task<string[]> Lacks(string last = LastDate, params string[] words)
    {
        var before = Entries();
        var said = await RunWith([MockRun, Folder, last, .. words]);

        Assert.That(said.Exit, Is.EqualTo(1), said.Error);
        Assert.That(said.Output, Is.Empty);
        Assert.That(Tools.Calls.Select(call => call.Tool).Distinct(), Is.SubsetOf(new[] { "aspire", "curl" }));
        Assert.That(Entries(), Is.EqualTo(before), "nothing was written");
        return said.ErrorLines;
    }

    private string[] Entries() => Directory.Exists(Folder) ? [.. Directory.EnumerateFileSystemEntries(Folder, "*", SearchOption.AllDirectories).Order()] : [];

    [TestCase("dotnet")]
    [TestCase("aspire")]
    [TestCase("curl")]
    public async Task A_command_that_the_machine_lacks_is_named(string command)
    {
        Tools.Without(command);

        Assert.That(await Lacks(), Is.EqualTo(new[] { $"There is no {command} on the PATH." }));
    }

    [Test]
    public async Task A_date_that_takes_no_d_is_named()
    {
        Tools.OfTheSystemIs("date", "date-without-d");

        Assert.That(await Lacks(), Has.Length.EqualTo(1).And.All.Contains("date").And.All.Contains("-d"));
    }

    [Test]
    public async Task The_mock_run_has_to_have_come_to_its_reconciliation()
    {
        File.Delete(Path.Combine(MockRun, "reconciliation.txt"));

        Assert.That(await Lacks(), Is.EqualTo(new[] { $"{MockRun} has no reconciliation.txt: it is the folder of no mock run that came to its end." }));
    }

    /// <summary>A mock run whose reconciliation fails writes its report too, and a parallel run after it could only end with a difference.</summary>
    [TestCase("result fails")]
    [TestCase("result passes not")]
    [TestCase("")]
    public async Task The_mock_run_has_to_have_passed(string result)
    {
        await File.WriteAllTextAsync(Path.Combine(MockRun, "reconciliation.txt"), $"layer counts control-totals core passes 0\n{result}\n");

        Assert.That(await Lacks(), Is.EqualTo(new[] { $"{MockRun}/reconciliation.txt does not say that the reconciliation passes. A parallel run follows a mock run that passed." }));
    }

    [Test]
    public async Task The_package_of_the_mock_run_has_to_say_the_day_that_it_is_as_at([Values] bool there)
    {
        var control = Path.Combine(MockRun, "package", "control.json");
        File.Delete(control);
        if (there)
        {
            await File.WriteAllTextAsync(control, """{"form":2,"asAt":"some day"}""");
        }

        Assert.That(await Lacks(), Has.Length.EqualTo(1).And.All.Contains(control));
    }

    [TestCase("2026-12-05", "is not after 2026-12-05")]
    [TestCase("2026-12-20", "no first day of a month")]
    [TestCase("2027-02-01", "2 first days of a month")]
    [TestCase("2028-01-01", "13 first days of a month")]
    public async Task The_last_date_has_to_be_one_with_which_a_run_has_one_payment_date(string last, string why) =>
        Assert.That(await Lacks(last), Has.Length.EqualTo(1).And.All.Contains(last).And.All.Contains(why));

    [TestCase("2026-12-05", "2027-01-01")]
    [TestCase("2026-12-05", "2027-01-31")]
    [TestCase("2026-12-31", "2027-01-01")]
    [TestCase("2026-11-30", "2026-12-31")]
    public async Task A_run_with_one_payment_date_is_taken(string asAt, string last)
    {
        Tools.Packages(asAt, StandInTools.MigrationBank);
        Directory.Delete(Path.Combine(MockRun, "package"), recursive: true);
        Tools.PackageInto(MockRun);

        var said = await RunWith([MockRun, Folder, last]);

        Assert.That(said.Exit, Is.Zero, said.Error);
    }

    [TestCase("bank-api", "http://127.0.0.1:14410")]
    [TestCase("bank-worker", "http://127.0.0.1:14411")]
    public async Task A_host_that_does_not_run_is_named(string host, string address)
    {
        Tools.On($"alive-{host}", "code=000");

        Assert.That(await Lacks(), Has.Length.EqualTo(1).And.All.StartsWith($"{host} does not answer at {address}/alive"));
    }

    [Test]
    public async Task The_password_of_the_core_is_the_one_secret_of_the_local_run_that_it_needs()
    {
        foreach (var other in Tools.Secrets.Keys.Where(name => name != "mybank-core-password"))
        {
            Tools.WithoutSecret(other);
        }

        var said = await Run();
        Assert.That(said.Exit, Is.Zero, said.Error);
        Directory.Delete(Folder, recursive: true);
        Tools.WithoutSecret("mybank-core-password");

        var again = await Run();

        Assert.That(again.Exit, Is.EqualTo(1));
        Assert.That(again.ErrorLines, Has.Length.EqualTo(1).And.All.Contains("Parameters:mybank-core-password"));
    }

    [Test]
    public async Task The_password_of_Fineracts_user_is_looked_for_when_an_extract_will_be_made()
    {
        Variables["XDG_CONFIG_HOME"] = Path.Combine(Place, "elsewhere");
        Variables["Fineract__Password"] = "given";

        Assert.That(await Lacks(), Has.Length.EqualTo(1).And.All.Contains("password of Fineract's user").And.None.Contains("Fineract__Password"));

        Holds("plans", "legacy-figures.jsonl");
        var said = await Run("from=forward");
        Assert.That(said.Exit, Is.Zero, said.Error);
    }

    [Test]
    public async Task Every_lack_is_listed()
    {
        File.Delete(Path.Combine(MockRun, "reconciliation.txt"));
        Tools.On("alive-bank-worker", "code=000");

        Assert.That(await Lacks("2026-12-20"), Has.Length.EqualTo(3));
    }

    // ---- R7: the folder ----

    [Test]
    public async Task A_folder_that_holds_something_is_refused_a_run_from_the_first_part([Values("", "from=plans")] string word)
    {
        Holds("parallel-run.log");

        Assert.That(await Lacks(words: word.Length == 0 ? [] : [word]), Has.Length.EqualTo(1).And.All.StartsWith($"{Folder} is not empty"));
    }

    [Test]
    public async Task A_folder_in_a_working_tree_of_git_is_refused()
    {
        Directory.CreateDirectory(Path.Combine(Place, ".git"));

        Assert.That(await Lacks(), Is.Not.Empty.And.All.Contains("working tree of git"));
    }

    [TestCase("from=legacy", "plans")]
    [TestCase("from=extract", "plans")]
    [TestCase("from=figures", "plans", "extract")]
    [TestCase("from=forward", "plans", "legacy-figures.jsonl")]
    [TestCase("from=compare", "plans", "legacy-figures.jsonl")]
    public async Task A_later_part_needs_what_it_and_the_parts_after_it_read(string word, params string[] needed)
    {
        Directory.CreateDirectory(Folder);
        foreach (var lacking in needed)
        {
            Directory.Delete(Folder, recursive: true);
            Holds([.. needed.Except([lacking])]);

            Assert.That(await Lacks(words: word), Has.Length.EqualTo(1).And.All.Contains($"{Folder} has no {lacking}"));
        }

        Directory.Delete(Folder, recursive: true);
        Holds([.. needed, "parallel-run.log"]);
        var said = await Run(word);
        Assert.That(said.Exit, Is.Zero, said.Error);
        foreach (var entry in needed)
        {
            var file = Directory.Exists(Path.Combine(Folder, entry)) ? Path.Combine(Folder, entry, "a file") : Path.Combine(Folder, entry);
            Assert.That(await File.ReadAllTextAsync(file), Is.EqualTo($"{entry} of an earlier run\n"), "it was not written over");
        }
    }

    [TestCase("from=legacy", "extract", "plans")]
    [TestCase("from=extract", "legacy-figures.jsonl", "plans")]
    [TestCase("from=forward", "parallel-run.txt", "plans", "legacy-figures.jsonl")]
    public async Task A_later_part_writes_over_nothing(string word, string there, params string[] needed)
    {
        Holds([.. needed, there]);

        Assert.That(await Lacks(words: word), Has.Length.EqualTo(1).And.All.Contains($"{Folder} holds {there}"));
    }
}
