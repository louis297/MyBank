using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG7 R14: what lets a mock run go on, what stops it, and the exit status of the run.</summary>
public sealed class MockRunOutcomeTests : MockRunFixture
{
    [Test]
    public async Task A_control_report_whose_checks_differ_lets_the_run_go_on()
    {
        Tools.On("report", "status=3");

        var said = await Run();

        Assert.That(said.Exit, Is.Zero, said.Error);
        Assert.That(said.OutputLines, Has.One.Matches("^part report 3 [0-9]+$").And.One.StartsWith("control-report "));
        Assert.That(Tools.Keys, Has.Member("extract"));
    }

    [TestCase("report", 1)]
    [TestCase("report", 2)]
    [TestCase("extract", 1)]
    [TestCase("extract", 3)]
    [TestCase("profile", 1)]
    [TestCase("package", 1)]
    [TestCase("load", 1)]
    [TestCase("load", 2)]
    [TestCase("reconcile", 1)]
    [TestCase("reconcile", 2)]
    public async Task A_part_that_fails_stops_the_run(string part, int status)
    {
        Tools.On(part, $"status={status}");

        var said = await Run();

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(said.OutputLines[^2], Does.Match($"^part {part} {status} [0-9]+$"));
        Assert.That(said.OutputLines[^1], Does.Match($"^mock-run stopped {part} [0-9]+$"));
        Assert.That(Log[^2..], Is.EqualTo(said.OutputLines[^2..]));
        Assert.That(Tools.Keys[^1], Is.EqualTo(part), "nothing was called after it");
    }

    [Test]
    public async Task What_the_parts_before_a_stop_wrote_stays()
    {
        Tools.On("package", StandInTools.WritesNothing);

        await Run();

        Assert.That(Directory.EnumerateFileSystemEntries(Folder).Select(Path.GetFileName), Is.EquivalentTo(new[] { "control-report.txt", "extract", "profile.txt", "mock-run.log" }));
    }

    [TestCase(0, 0, 0, "passes")]
    [TestCase(0, 3, 3, "fails")]
    [TestCase(3, 3, 3, "fails")]
    [TestCase(3, 0, 0, "passes")]
    public async Task The_reconciliation_says_how_the_run_ends(int load, int reconcile, int exit, string word)
    {
        Tools.On("load", $"status={load}");
        Tools.On("reconcile", $"status={reconcile}");

        var said = await Run();

        Assert.That(said.Exit, Is.EqualTo(exit));
        Assert.That(said.OutputLines, Has.One.Matches($"^part load {load} [0-9]+$"));
        Assert.That(said.OutputLines[^2], Does.Match($"^part reconcile {reconcile} [0-9]+$"));
        Assert.That(said.OutputLines[^1], Does.Match($"^mock-run {word} [0-9]+$"));
        Assert.That(Log[^1], Is.EqualTo(said.OutputLines[^1]));
    }

    [TestCase("extract")]
    [TestCase("load")]
    public async Task An_interrupt_ends_the_part_that_is_at_work(string part)
    {
        Tools.On(part, "sleep 60");

        var said = await RunWith([Folder], interruptAt: part);

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(Log[^2], Does.Match($"^part {part} [0-9]+ [0-9]+$"));
        Assert.That(Log[^1], Does.Match($"^mock-run stopped {part} [0-9]+$"));
        Assert.That(said.OutputLines[^2..], Is.EqualTo(Log[^2..]));
        Assert.That(Tools.Keys[^1], Is.EqualTo(part), "nothing was called after it");
        Assert.That(Tools.Events()[^1].Event, Is.EqualTo("begin"), "the command was ended, and did not end by itself");
    }

    [Test]
    public async Task An_interrupt_of_the_build_begins_no_part()
    {
        Tools.On("build-bank", "sleep 60");

        var said = await RunWith([Folder], interruptAt: "build-bank");

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(Tools.Keys[^1], Is.EqualTo("build-bank"));
    }
}
