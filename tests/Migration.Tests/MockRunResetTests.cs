using Microsoft.Data.SqlClient;
using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG7 R10: the part <c>reset</c>, which stops both hosts, resets the local bank's database, and starts both hosts.</summary>
public sealed class MockRunResetTests : MockRunFixture
{
    /// <summary>For <see cref="StandInTools.On"/>: counts the calls of a key in <c>asked</c>.</summary>
    private const string Count = "echo asked >> \"$tools/asked-$key\"; mapfile -t asked < \"$tools/asked-$key\"; asked=${#asked[@]}; ";

    private static readonly string[] Steps =
    [
        "stop-bank-worker", "stop-bank-api", "alive-bank-api", "alive-bank-worker", "reset", "start-bank-api", "start-bank-worker", "health-bank-api", "health-bank-worker",
    ];

    [SetUp]
    public void BeginAtTheReset()
    {
        Holds("package");
        Variables["MYBANK_MOCK_RUN_WAIT"] = "1";
    }

    [Test]
    public async Task Both_hosts_are_stopped_for_the_reset_and_started_after_it()
    {
        var said = await Run("from=reset");

        Assert.That(said.OutputLines, Has.One.Matches("^part reset 0 [0-9]+$"), said.Error);
        Assert.That(OfTheReset(), Is.EqualTo(Steps));
        Assert.That(Tools.The("stop-bank-worker").Arguments, Is.EqualTo(new[] { "resource", "bank-worker", "stop", "--apphost", "src/AppHost" }));
        Assert.That(Tools.The("start-bank-api").Arguments, Is.EqualTo(new[] { "resource", "bank-api", "start", "--apphost", "src/AppHost" }));
        Assert.That(Tools.The("reset").AfterTheDashes, Is.EqualTo(new[] { "reset" }));
        Assert.That(Tools.The("reset").Arguments[..4], Is.EqualTo(new[] { "run", "--no-build", "--project", "src/SchemaApplicator" }));
        Assert.That(Tools.The("health-bank-worker").Url, Is.EqualTo("http://127.0.0.1:14411/health"));
    }

    [Test]
    public async Task The_schema_applicator_is_given_the_five_connection_strings_and_no_other_command_the_administrators_or_the_owners()
    {
        Variables["ConnectionStrings__Admin"] = "of whoever runs the script";
        Variables["ConnectionStrings__Owner"] = "of whoever runs the script";

        await Run("from=reset");

        var given = Tools.The("reset").Variables;
        Assert.That(given.Keys, Is.EquivalentTo(new[] { "ConnectionStrings__Admin", "ConnectionStrings__Owner", "ConnectionStrings__Core", "ConnectionStrings__Channels", "ConnectionStrings__Payments" }));
        foreach (var (name, login, password) in new[]
        {
            ("Admin", "sa", "sqlserver-sa-password"), ("Owner", "mybank_owner", "mybank-owner-password"), ("Core", "mybank_core", "mybank-core-password"),
            ("Channels", "mybank_channels", "mybank-channels-password"), ("Payments", "mybank_payments", "mybank-payments-password"),
        })
        {
            var read = new SqlConnectionStringBuilder(given[$"ConnectionStrings__{name}"]);
            Assert.That(
                (read.DataSource, read.InitialCatalog, read.UserID, read.Password, read.TrustServerCertificate),
                Is.EqualTo(("127.0.0.1,14433", "MyBank", login, Tools.Secrets[password], true)));
        }

        Assert.That(
            Tools.Calls.Where(call => call.Key != "reset").SelectMany(call => call.Variables.Keys),
            Has.None.EqualTo("ConnectionStrings__Admin").And.None.EqualTo("ConnectionStrings__Owner"));
    }

    [Test]
    public async Task The_reset_waits_until_neither_host_answers()
    {
        Variables["MYBANK_MOCK_RUN_WAIT"] = "20";
        Tools.On("alive-bank-worker", Count + "if [ \"$asked\" -lt 4 ]; then code=200; fi");

        await Run("from=reset");

        Assert.That(OfTheReset()[..8], Is.EqualTo(new[] { "stop-bank-worker", "stop-bank-api", "alive-bank-api", "alive-bank-worker", "alive-bank-worker", "alive-bank-worker", "reset", "start-bank-api" }));
    }

    [Test]
    public async Task The_part_waits_until_each_host_is_healthy()
    {
        Variables["MYBANK_MOCK_RUN_WAIT"] = "20";
        Tools.On("health-bank-api", Count + "case \"$asked\" in 1) code=000 ;; 2) code=503 ;; esac");

        var said = await Run("from=reset");

        Assert.That(said.OutputLines, Has.One.Matches("^part reset 0 [0-9]+$"), said.Error);
        Assert.That(OfTheReset()[^4..], Is.EqualTo(new[] { "health-bank-api", "health-bank-api", "health-bank-api", "health-bank-worker" }));
    }

    [Test]
    public async Task A_check_that_is_degraded_does_not_hold_the_part_up()
    {
        Tools.On("health-bank-api", """answer='{"status":"degraded","checks":[{"name":"channels:backend","status":"degraded"}]}'""");

        var said = await Run("from=reset");

        Assert.That(said.OutputLines, Has.One.Matches("^part reset 0 [0-9]+$"), said.Error);
    }

    [TestCase("stop-bank-worker", "status=7", 7)]
    [TestCase("stop-bank-api", "status=7", 7)]
    [TestCase("alive-bank-worker", "code=200", 1)]
    [TestCase("reset", "status=1", 1)]
    [TestCase("start-bank-worker", "status=7", 7)]
    [TestCase("health-bank-api", "code=503", 1)]
    [TestCase("health-bank-worker", "code=000", 1)]
    public async Task A_step_that_fails_stops_the_run_and_says_that_the_hosts_may_be_stopped(string step, string does, int status)
    {
        Tools.On(step, does);

        var said = await Run("from=reset");

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(said.OutputLines[^2], Does.Match($"^part reset {status} [0-9]+$"));
        Assert.That(said.OutputLines[^1], Does.Match("^mock-run stopped reset [0-9]+$"));
        IsToldOnce(said);
        Assert.That(Tools.Keys[^1], Is.EqualTo(step), "no later step is begun, and no request is sent");
    }

    [TestCase("stop-bank-api")]
    [TestCase("reset")]
    [TestCase("start-bank-api")]
    public async Task An_interrupt_of_the_part_says_that_the_hosts_may_be_stopped(string step)
    {
        Tools.On(step, "sleep 60");

        var said = await RunWith([Folder, "from=reset"], interruptAt: step);

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(said.OutputLines[^1], Does.Match("^mock-run stopped reset [0-9]+$"));
        IsToldOnce(said);
        Assert.That(Tools.Keys[^1], Is.EqualTo(step));
    }

    [Test]
    public async Task A_stop_of_a_later_part_says_nothing_of_the_hosts()
    {
        Tools.On("load", "status=1");

        var said = await Run("from=reset");

        Assert.That(said.OutputLines[^1], Does.Match("^mock-run stopped load [0-9]+$"));
        Assert.That(said.Error, Does.Not.Contain("the hosts may be stopped"));
    }

    /// <summary>The message is on the terminal and in the log, once in each.</summary>
    private void IsToldOnce(Said said)
    {
        Assert.That(said.ErrorLines, Has.Exactly(1).Contains("the hosts may be stopped"));
        Assert.That(Log, Has.Exactly(1).Contains("the hosts may be stopped"));
    }

    [TestCase("soon")]
    [TestCase("-1")]
    public async Task A_wait_that_is_no_number_of_seconds_is_refused(string wait)
    {
        Variables["MYBANK_MOCK_RUN_WAIT"] = wait;

        var said = await Run("from=reset");

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(said.ErrorLines, Is.EqualTo(new[] { "MYBANK_MOCK_RUN_WAIT is no whole number of seconds." }));
    }

    /// <summary>The calls of the part, in their order.</summary>
    private string[] OfTheReset()
    {
        var keys = Tools.Keys.SkipWhile(key => key != "stop-bank-worker").ToList();
        return [.. keys.Take(keys.LastIndexOf("health-bank-worker") + 1 is var all and > 0 ? all : keys.Count)];
    }
}
