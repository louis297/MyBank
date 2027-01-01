using System.Globalization;
using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG7 R8 and R15: the log of a mock run, and what the script writes.</summary>
public sealed class MockRunLogTests : MockRunFixture
{
    [Test]
    public async Task The_log_begins_with_the_part_and_the_instant_at_which_the_run_began()
    {
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);

        await Run();

        var line = Log[0].Split(' ');
        Assert.That(line[..2], Is.EqualTo(new[] { "run", "report" }));
        Assert.That(line, Has.Length.EqualTo(3));
        Assert.That(line[2], Does.EndWith("Z"));
        Assert.That(DateTimeOffset.Parse(line[2], CultureInfo.InvariantCulture), Is.InRange(before, DateTimeOffset.UtcNow));
        Assert.That(ModeOf(Path.Combine(Folder, "mock-run.log")), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite));
    }

    [TestCase("extract")]
    [TestCase("profile")]
    [TestCase("package")]
    [TestCase("reset")]
    [TestCase("load")]
    [TestCase("reconcile")]
    public async Task What_the_command_of_a_part_writes_is_in_the_log_under_the_part_and_on_the_output_that_it_was_written_to(string part)
    {
        var said = await Run();

        var of = Of(part);
        Assert.That(of[..^1], Is.SupersetOf(new[] { $"{part} says what it did", $"{part} says what it saw" }));
        Assert.That(of[^1], Does.Match($"^part {part} 0 [0-9]+$"));
        Assert.That(said.OutputLines, Has.One.EqualTo($"{part} says what it did").And.One.EqualTo(of[^1]).And.No.Member($"{part} says what it saw"));
        Assert.That(said.ErrorLines, Has.One.EqualTo($"{part} says what it saw").And.No.Member($"{part} says what it did"));
    }

    [Test]
    public async Task A_whole_run_has_a_line_for_each_part_and_one_for_itself()
    {
        var said = await Run();

        Assert.That(said.Exit, Is.Zero, said.Error);
        Assert.That(Log.Where(line => line.StartsWith("== ", StringComparison.Ordinal)), Is.EqualTo(Parts.Select(part => $"== {part}")));
        Assert.That(Log.Where(line => line.StartsWith("part ", StringComparison.Ordinal)).Select(line => line[..line.LastIndexOf(' ')]), Is.EqualTo(Parts.Select(part => $"part {part} 0")));
        Assert.That(Log[^1], Does.Match("^mock-run passes [0-9]+$"));
        Assert.That(said.OutputLines.Where(Says), Is.EqualTo(Log.Where(Says)));

        static bool Says(string line) => line.Split(' ')[0] is "build" or "control-report" or "part" or "mock-run";
    }

    [Test]
    public async Task What_report_says_beside_its_report_is_in_the_log()
    {
        var said = await Run();

        Assert.That(Of("report")[0], Is.EqualTo("report says what it saw"));
        Assert.That(said.ErrorLines, Has.One.EqualTo("report says what it saw"));
    }

    [Test]
    public async Task A_line_that_a_command_does_not_end_is_all_there()
    {
        Tools.On("extract", "printf 'the last words'; sleep 0.2; printf ', and then some'");

        await Run();

        Assert.That(Written("mock-run.log"), Does.Contain("the last words, and then some"));
    }

    [Test]
    public async Task The_Aspire_CLI_is_told_to_write_no_colours()
    {
        Tools.On("stop-bank-api", "if [ -z \"${NO_COLOR:-}\" ]; then printf '\\e[2mgrey\\e[0m\\n'; fi");

        var said = await Run();

        Assert.That(said.Exit, Is.Zero, said.Error);
        Assert.That(Written("mock-run.log"), Does.Not.Contain("\e["));
    }

    [Test]
    public async Task The_seconds_of_a_part_are_those_of_its_command()
    {
        Tools.On("profile", "sleep 1.2");

        await Run();

        Assert.That(Of("profile")[^1], Does.Match("^part profile 0 [12]$"));
    }

    [Test]
    public async Task The_build_is_said_before_the_first_part_and_what_it_writes_goes_to_the_terminal_alone()
    {
        Tools.On("build-bank", "echo 'the build says much'");

        var said = await Run();

        Assert.That(Log[1], Does.Match("^build [0-9]+$"));
        Assert.That(Log[2], Is.EqualTo("== report"));
        Assert.That(said.OutputLines[..2], Is.EqualTo(new[] { "the build says much", Log[1] }));
        Assert.That(Written("mock-run.log"), Does.Not.Contain("the build says much"));
    }

    [TestCase("build-bank")]
    [TestCase("build-legacy")]
    public async Task A_build_that_fails_begins_no_part(string build)
    {
        Tools.On(build, "status=1");

        var said = await Run();

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(Log, Has.Length.EqualTo(2).And.One.Matches("^build [0-9]+$"));
        Assert.That(said.ErrorLines, Has.Length.EqualTo(1));
        Assert.That(said.Error, Does.Contain("build"));
        Assert.That(Tools.Keys, Has.No.Member("report"));
    }

    [Test]
    public async Task A_second_run_on_a_folder_appends()
    {
        Tools.On("load", "status=1");
        await Run();
        var first = Log;
        Tools.On("load", string.Empty);

        var said = await Run("from=load");

        Assert.That(said.Exit, Is.Zero, said.Error);

        Assert.That(Log[..first.Length], Is.EqualTo(first));
        Assert.That(Log[first.Length], Does.StartWith("run load "));
        Assert.That(Log.Count(line => line.StartsWith("run ", StringComparison.Ordinal)), Is.EqualTo(2));
    }

    [Test]
    public async Task No_secret_is_written()
    {
        var said = await Run();

        Assert.That(said.OutputLines[^1], Does.StartWith("mock-run passes "));
        var texts = Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories).Select(File.ReadAllText).Append(said.Output).Append(said.Error).ToList();
        foreach (var secret in Tools.Secrets.Values.Append(StoredPassword))
        {
            Assert.That(texts, Has.None.Contains(secret));
        }
    }

    /// <summary>The lines of the log under a part, up to its last.</summary>
    private string[] Of(string part) => [.. Log.SkipWhile(line => line != $"== {part}").Skip(1).TakeWhile(line => line.Split(' ')[0] is not ("==" or "mock-run"))];
}
