using Microsoft.Data.SqlClient;
using MyBank.SchemaApplicator.Tests.Support;
using MyBank.Testing;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R4 to R6: the command.</summary>
public sealed class CommandTests
{
    private const string Admin = "ConnectionStrings__Admin";
    private const string Owner = "ConnectionStrings__Owner";
    private const string Core = "ConnectionStrings__Core";
    private const string Channels = "ConnectionStrings__Channels";
    private const string Payments = "ConnectionStrings__Payments";

    [TestCase]
    [TestCase("apply", "provision")]
    [TestCase("migrate")]
    public async Task Anything_but_one_known_verb_exits_with_2_and_names_the_three_verbs(params string[] args)
    {
        var run = await Run(args, new Dictionary<string, string?>());

        Assert.That(run.ExitCode, Is.EqualTo(2));
        Assert.That(run.Error, Does.Contain("provision").And.Contain("apply").And.Contain("reset"));
    }

    [Test]
    public async Task Apply_without_the_owner_connection_string_exits_with_2_and_names_the_variable()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        var environment = await Environment(database);
        environment.Remove(Owner);

        var run = await Run(["apply"], environment);

        Assert.That(run.ExitCode, Is.EqualTo(2));
        Assert.That(run.Error, Does.Contain(Owner));
    }

    [TestCase(Admin)]
    [TestCase(Owner)]
    [TestCase(Core)]
    [TestCase(Channels)]
    [TestCase(Payments)]
    public async Task Provision_without_any_one_of_the_five_exits_with_2_and_names_the_variable(string missing)
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        var environment = await Environment(database);
        environment[missing] = string.Empty;

        var run = await Run(["provision"], environment);

        Assert.That(run.ExitCode, Is.EqualTo(2));
        Assert.That(run.Error, Does.Contain(missing));
    }

    [Test]
    public async Task Reset_without_the_administrators_connection_string_exits_with_2_and_does_nothing()
    {
        await using var database = await TestRun.FreshDatabase();
        var environment = await Environment(database);
        environment.Remove(Admin);
        await MarkTheDatabase(database);

        var run = await Run(["reset"], environment);

        Assert.That(run.ExitCode, Is.EqualTo(2));
        Assert.That(run.Error, Does.Contain(Admin));
        Assert.That(await IsMarked(database), Is.True);
    }

    [Test]
    public async Task A_module_connection_string_whose_user_is_another_name_exits_with_2()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        var environment = await Environment(database);
        environment[Core] = new SqlConnectionStringBuilder(environment[Core]) { UserID = "mybank_channels" }.ConnectionString;

        var run = await Run(["provision"], environment);

        Assert.That(run.ExitCode, Is.EqualTo(2));
        Assert.That(run.Error, Does.Contain(Core).And.Contain("mybank_core"));
    }

    [Test]
    public async Task A_connection_string_with_no_password_exits_with_2()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        var environment = await Environment(database);
        environment[Payments] = new SqlConnectionStringBuilder(environment[Payments]) { Password = string.Empty }.ConnectionString;

        var run = await Run(["provision"], environment);

        Assert.That(run.ExitCode, Is.EqualTo(2));
        Assert.That(run.Error, Does.Contain(Payments));
    }

    [Test]
    public async Task Four_connection_strings_that_name_two_databases_exit_with_2()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        var environment = await Environment(database);
        environment[Channels] = new SqlConnectionStringBuilder(environment[Channels]) { InitialCatalog = "MyBankTest_other" }.ConnectionString;

        var run = await Run(["provision"], environment);

        Assert.That(run.ExitCode, Is.EqualTo(2));
        Assert.That(run.Error, Does.Contain("database"));
    }

    [Test]
    public async Task The_database_master_exits_with_2()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        var environment = await Environment(database);
        foreach (var name in new[] { Owner, Core, Channels, Payments })
        {
            environment[name] = new SqlConnectionStringBuilder(environment[name]) { InitialCatalog = "master" }.ConnectionString;
        }

        var run = await Run(["apply"], environment);

        Assert.That(run.ExitCode, Is.EqualTo(2));
        Assert.That(run.Error, Does.Contain("master"));
    }

    [Test]
    public async Task Apply_on_an_empty_test_database_exits_with_0_and_writes_a_line_for_each_script_and_a_second_says_nothing_changed()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        var environment = await Environment(database);

        var first = await Run(["apply"], environment);
        var second = await Run(["apply"], environment);

        Assert.That(first.ExitCode, Is.EqualTo(0), first.Error);
        foreach (var script in ScriptSet.Carried)
        {
            Assert.That(first.OutputLines, Has.One.Contains(script.FileName));
        }

        Assert.That(second.ExitCode, Is.EqualTo(0), second.Error);
        Assert.That(second.OutputLines, Is.EqualTo(new[] { "nothing was changed" }));
    }

    [Test]
    public async Task Apply_on_a_database_whose_journal_is_refused_exits_with_1_and_names_the_script()
    {
        await using var database = await TestRun.FreshDatabase();
        var environment = await Environment(database);
        await Sql.Execute(Sql.To(environment[Admin]!, database.Name), "UPDATE dbo.SchemaJournal SET Hash = 0x00 WHERE Number = 1");

        var run = await Run(["apply"], environment);

        Assert.That(run.ExitCode, Is.EqualTo(1));
        Assert.That(run.Error, Does.Contain("0001_module_schemas_and_roles.sql"));
    }

    [Test]
    public async Task Provision_on_a_test_database_exits_with_0_and_says_nothing_changed()
    {
        await using var database = await TestRun.FreshDatabase();

        var run = await Run(["provision"], await Environment(database));

        Assert.That(run.ExitCode, Is.EqualTo(0), run.Error);
        Assert.That(run.OutputLines, Is.EqualTo(new[] { "nothing was changed" }));
    }

    [Test]
    public async Task Reset_on_a_test_database_exits_with_0_and_builds_it_again()
    {
        await using var database = await TestRun.FreshDatabase();
        await MarkTheDatabase(database);

        var run = await Run(["reset"], await Environment(database));

        Assert.That(run.ExitCode, Is.EqualTo(0), run.Error);
        Assert.That(run.OutputLines[0], Is.EqualTo($"dropped the database {database.Name}"));
        Assert.That(await IsMarked(database), Is.False);
        Assert.That(await Sql.Scalar(database.Core, "SELECT COUNT(*) FROM dbo.SchemaJournal"), Is.EqualTo(ScriptSet.Carried.Count));
    }

    [Test]
    public async Task A_failure_that_is_not_of_SQL_Server_exits_with_1_and_names_the_verb()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        await Sql.Execute(database.Owner, """
            CREATE TABLE dbo.SchemaJournal (Number int NOT NULL, Name nvarchar(100) NOT NULL, Hash int NOT NULL);
            INSERT INTO dbo.SchemaJournal (Number, Name, Hash) VALUES (1, N'0001_module_schemas_and_roles.sql', 7);
            """);
        var environment = await Environment(database);

        CommandRun? run = null;
        Assert.That(async () => run = await Run(["apply"], environment), Throws.Nothing);

        Assert.That(run!.ExitCode, Is.EqualTo(1));
        Assert.That(run.Error, Does.StartWith("apply failed"));
    }

    /// <summary>The five variables for a test database, as the command reads them.</summary>
    private static async Task<Dictionary<string, string?>> Environment(TestDatabase database)
    {
        var server = await TestRun.Server();
        return new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [Admin] = server.AdministratorConnectionString,
            [Owner] = database.Owner,
            [Core] = database.Core,
            [Channels] = database.Channels,
            [Payments] = database.Payments,
        };
    }

    private static async Task MarkTheDatabase(TestDatabase database) =>
        await Sql.Execute(database.Owner, "CREATE TABLE core.Marker (Id int NOT NULL)");

    private static async Task<bool> IsMarked(TestDatabase database) =>
        await Sql.Scalar(database.Owner, "SELECT OBJECT_ID(N'core.Marker')") is not null;

    /// <summary>Runs the command in process and checks that neither writer holds a password or a connection string.</summary>
    private static async Task<CommandRun> Run(string[] args, Dictionary<string, string?> environment)
    {
        var output = new StringWriter();
        var error = new StringWriter();

        var exitCode = await Program.Run(args, environment, output, error);

        var run = new CommandRun(exitCode, output.ToString(), error.ToString());
        var server = await TestRun.Server();
        var secrets = server.LoginPasswords.All
            .Append(new SqlConnectionStringBuilder(server.AdministratorConnectionString).Password)
            .Concat(environment.Values.OfType<string>().Where(value => value.Length > 0));
        foreach (var secret in secrets)
        {
            Assert.That(run.Output, Does.Not.Contain(secret));
            Assert.That(run.Error, Does.Not.Contain(secret));
        }

        return run;
    }

    private sealed record CommandRun(int ExitCode, string Output, string Error)
    {
        public IReadOnlyList<string> OutputLines =>
            Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
