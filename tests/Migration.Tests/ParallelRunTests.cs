using System.Globalization;
using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG8 R1, R3, R4, R7, R8, R13 and R14: what <c>parallel-run.sh</c> calls, with which settings, what lets it go on, and its log.</summary>
public sealed class ParallelRunTests : ParallelRunFixture
{
    private IReadOnlyList<Call> Commands => [.. Tools.Calls.Where(call => call.Tool == "dotnet")];

    // ---- R3, R13 and R14: the parts ----

    [Test]
    public async Task The_six_parts_are_called_one_after_the_other_and_the_run_passes()
    {
        var said = await Run("migration");

        Assert.That(said.Exit, Is.Zero, said.Error);
        Assert.That(said.OutputLines[^1], Does.Match("^parallel-run passes [0-9]+$"));
        Assert.That(
            Commands.Select(call => call.Key),
            Is.EqualTo((string[])["build-bank", "build-legacy", .. Enumerable.Repeat("plan", 30), "extend", "extract", "figures", "forward", "compare"]));
        Assert.That(Tools.Events().Select(its => its.Event).Chunk(2), Is.All.EqualTo(new[] { "begin", "end" }), "no call begins before the one before it ended");
        Assert.That(Commands.Where(call => call.Key == "plan").Select(call => call.AfterTheDashes), Is.EqualTo(Dates.Select(date => new[] { "plan", date, "migration" })));
        Assert.That(Tools.The("extend").AfterTheDashes, Is.EqualTo(new[] { "extend", $"last={LastDate}", "migration" }));
        Assert.That(Tools.The("extract").AfterTheDashes, Is.EqualTo(new[] { "extract", $"{Folder}/extract" }));
        Assert.That(Tools.The("figures").AfterTheDashes, Is.EqualTo(new[] { "figures", $"{Folder}/extract", "2026-12-05", $"{Folder}/legacy-figures.jsonl" }));
        Assert.That(Tools.The("forward").AfterTheDashes, Is.EqualTo(new[] { "forward", $"{MockRun}/package", $"{Folder}/plans" }));
        Assert.That(
            Tools.The("compare").AfterTheDashes,
            Is.EqualTo(new[] { "compare", $"{MockRun}/package", $"{Folder}/plans", $"{Folder}/legacy-figures.jsonl", $"{Folder}/parallel-run.txt" }));
    }

    [Test]
    public async Task Each_command_is_run_at_the_root_without_a_build_and_the_legacy_tooling_for_two_verbs_alone()
    {
        await Run();

        var verbs = Commands.Where(call => !call.Key.StartsWith("build", StringComparison.Ordinal)).ToList();
        Assert.That(Tools.Calls.Select(call => call.Folder), Is.All.EqualTo(Root));
        Assert.That(verbs.Select(call => call.Arguments), Is.All.Contains("--no-build"));
        Assert.That(verbs.Where(call => call.Arguments.Contains("legacy/src/Tooling")).Select(call => call.Key).Distinct(), Is.EqualTo(new[] { "plan", "extend" }));
        Assert.That(verbs.Where(call => call.Arguments.Contains("src/Migration")).Select(call => call.Key), Is.EqualTo(new[] { "extract", "figures", "forward", "compare" }));
        Assert.That(Tools.The("build-bank").Arguments[..2], Is.EqualTo(new[] { "build", "MyBank.slnx" }));
        Assert.That(Tools.The("build-legacy").Arguments[..2], Is.EqualTo(new[] { "build", "legacy/MyBank.Legacy.slnx" }));
    }

    [Test]
    public async Task The_plan_of_each_date_is_a_file_for_its_owner_alone()
    {
        var said = await Run();

        var files = Directory.EnumerateFiles(Path.Combine(Folder, "plans")).Order().ToList();
        Assert.That(files.Select(Path.GetFileName), Is.EqualTo(Dates.Select(date => $"{date}.txt")));
        Assert.That(files.Zip(Dates).All(its => File.ReadAllText(its.First) == $"the plan of plan {its.Second}\n"), "each holds what the tooling wrote for its date, and with no input word it is given none");
        Assert.That(files.Select(ModeOf), Is.All.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite));
        Assert.That(ModeOf(Folder), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));
        Assert.That(said.Output, Does.Not.Contain("the plan of"));
    }

    [TestCase("from=legacy", new[] { "plans" }, new[] { "build-bank", "build-legacy", "extend", "extract", "figures", "forward", "compare" })]
    [TestCase("from=extract", new[] { "plans" }, new[] { "build-bank", "extract", "figures", "forward", "compare" })]
    [TestCase("from=forward", new[] { "plans", "legacy-figures.jsonl" }, new[] { "build-bank", "forward", "compare" })]
    public async Task A_run_from_a_later_part_builds_the_legacy_tooling_only_when_it_calls_it(string from, string[] holds, string[] calls)
    {
        Holds(holds);

        var said = await Run(from, "migration");

        Assert.That(said.Exit, Is.Zero, said.Error);
        Assert.That(Commands.Select(call => call.Key), Is.EqualTo(calls));
    }

    // ---- The settings ----

    [Test]
    public async Task Each_command_is_given_the_settings_of_its_part_and_no_other()
    {
        foreach (var name in new[]
        {
            "ConnectionStrings__Admin", "ConnectionStrings__Owner", "ConnectionStrings__Core", "Bank__TimeZone", "Core__Eod__StartTime", "Migration__TransitAccounts__NZD",
            "Migration__SettlementAccounts__AUD", "Fineract__BaseUrl", "Fineract__Tenant", "Fineract__User", "Fineract__Password",
        })
        {
            Variables[name] = "of whoever runs the script";
        }

        await Run();

        var core = $"Server=127.0.0.1,14433;Database=MyBank;User ID=mybank_core;Password={Tools.Secrets["mybank-core-password"]};TrustServerCertificate=true";
        Assert.That(Tools.The("compare").Variables, Is.EquivalentTo(new Dictionary<string, string> { ["ConnectionStrings__Core"] = core, ["Bank__TimeZone"] = "Pacific/Auckland" }));
        Assert.That(Tools.The("forward").Variables, Is.EquivalentTo(new Dictionary<string, string>
        {
            ["ConnectionStrings__Core"] = core,
            ["Bank__TimeZone"] = "Pacific/Auckland",
            ["Migration__SettlementAccounts__NZD"] = "1010-NZD",
            ["Migration__SettlementAccounts__USD"] = "1010-USD",
        }));
        Assert.That(Tools.The("extract").Variables, Is.EquivalentTo(new Dictionary<string, string>
        {
            ["Fineract__BaseUrl"] = "http://127.0.0.1:14480/fineract-provider/api/v1",
            ["Fineract__Tenant"] = "default",
            ["Fineract__User"] = "mifos",
            ["Fineract__Password"] = StoredPassword,
        }));
        Assert.That(Tools.Calls.Where(call => call.Key is not ("compare" or "forward" or "extract")).Select(call => call.Variables), Is.All.Empty);
    }

    [Test]
    public async Task The_local_bank_is_asked_for_two_reads_and_no_other_machine_is_named()
    {
        await Run();

        var requests = Tools.Calls.Where(call => call.Tool == "curl").ToList();
        Assert.That(requests.Select(call => $"{call.Method} {call.Url} {call.Credential}"), Is.EqualTo(new[] { "GET http://127.0.0.1:14410/alive ", "GET http://127.0.0.1:14411/alive " }));
        Assert.That(Tools.Calls.Where(call => call.Tool == "aspire").Select(call => string.Join(' ', call.Arguments)), Is.EqualTo(new[] { "secret get Parameters:mybank-core-password --apphost src/AppHost" }));
    }

    // ---- R8: what lets a run go on ----

    [TestCase("plan", "plans", 1)]
    [TestCase("plan", "plans", 2)]
    [TestCase("extend", "legacy", 1)]
    [TestCase("extract", "extract", 1)]
    [TestCase("figures", "figures", 3)]
    [TestCase("forward", "forward", 1)]
    [TestCase("compare", "compare", 1)]
    public async Task A_part_that_fails_stops_the_run(string verb, string part, int status)
    {
        Tools.On(verb, $"status={status}");

        var said = await Run();

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(said.OutputLines[^2], Does.Match($"^part {part} {status} [0-9]+$"));
        Assert.That(said.OutputLines[^1], Does.Match($"^parallel-run stopped {part} [0-9]+$"));
        Assert.That(Log[^2..], Is.EqualTo(said.OutputLines[^2..]));
        Assert.That(Tools.Keys[^1], Is.EqualTo(verb), "nothing was called after it");
        Assert.That(Tools.Keys.Count(key => key == verb), Is.EqualTo(1), "a plan that fails is the last that is asked for");
    }

    [TestCase(0, 0, 0, "passes")]
    [TestCase(3, 0, 3, "fails")]
    [TestCase(0, 3, 3, "fails")]
    [TestCase(3, 3, 3, "fails")]
    public async Task What_forward_and_compare_found_is_the_exit_status_of_the_run(int forward, int compare, int exit, string word)
    {
        Tools.On("forward", $"status={forward}");
        Tools.On("compare", $"status={compare}");

        var said = await Run();

        Assert.That(said.Exit, Is.EqualTo(exit));
        Assert.That(said.OutputLines, Has.One.Matches($"^part forward {forward} [0-9]+$"));
        Assert.That(said.OutputLines[^2], Does.Match($"^part compare {compare} [0-9]+$"));
        Assert.That(said.OutputLines[^1], Does.Match($"^parallel-run {word} [0-9]+$"));
    }

    [Test]
    public async Task An_interrupt_ends_the_part_that_is_at_work()
    {
        Tools.On("extend", "sleep 60");

        var said = await RunWith([MockRun, Folder, LastDate], interruptAt: "extend");

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(Log[^1], Does.Match("^parallel-run stopped legacy [0-9]+$"));
        Assert.That(Tools.Events()[^1].Event, Is.EqualTo("begin"), "the command was ended, and did not end by itself");
    }

    [Test]
    public async Task A_build_that_fails_begins_no_part([Values("build-bank", "build-legacy")] string build)
    {
        Tools.On(build, "status=1");

        var said = await Run();

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(Log, Has.Length.EqualTo(2));
        Assert.That(Tools.Keys[^1], Is.EqualTo(build));
    }

    // ---- R7: the log ----

    [Test]
    public async Task The_log_says_when_the_run_began_what_each_part_wrote_and_how_long_it_took()
    {
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);

        var said = await Run();

        var line = Log[0].Split(' ');
        Assert.That(line[..2], Is.EqualTo(new[] { "run", "plans" }));
        Assert.That(DateTimeOffset.Parse(line[2], CultureInfo.InvariantCulture), Is.InRange(before, DateTimeOffset.UtcNow));
        Assert.That(Log[1], Does.Match("^build [0-9]+$"));
        Assert.That(Log.Where(its => its.StartsWith("== ", StringComparison.Ordinal)), Is.EqualTo(Parts.Select(part => $"== {part}")));
        Assert.That(Log.Where(its => its.StartsWith("part ", StringComparison.Ordinal)).Select(its => its[..its.LastIndexOf(' ')]), Is.EqualTo(Parts.Select(part => $"part {part} 0")));
        foreach (var verb in new[] { "extend", "extract", "figures", "forward", "compare" })
        {
            Assert.That(Log, Has.One.EqualTo($"{verb} says what it did").And.One.EqualTo($"{verb} says what it saw"));
            Assert.That(said.OutputLines, Has.One.EqualTo($"{verb} says what it did").And.No.Member($"{verb} says what it saw"));
            Assert.That(said.ErrorLines, Has.One.EqualTo($"{verb} says what it saw"));
        }

        Assert.That(ModeOf(Path.Combine(Folder, "parallel-run.log")), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite));
        foreach (var secret in Tools.Secrets.Values.Append(StoredPassword))
        {
            Assert.That(Written("parallel-run.log") + said.Output + said.Error, Does.Not.Contain(secret));
        }
    }

    [Test]
    public async Task A_run_that_stopped_is_taken_up_on_the_same_folder_and_appends_to_its_log()
    {
        Tools.On("forward", "status=1");
        await Run();
        var first = Log;
        Tools.On("forward", string.Empty);

        var said = await Run("from=forward");

        Assert.That(said.Exit, Is.Zero, said.Error);
        Assert.That(Log[..first.Length], Is.EqualTo(first));
        Assert.That(Log[first.Length], Does.StartWith("run forward "));
        Assert.That(Directory.EnumerateFileSystemEntries(MockRun).Select(Path.GetFileName), Is.EquivalentTo(new[] { "package", "reconciliation.txt" }), "the folder of the mock run is only read");
    }
}
