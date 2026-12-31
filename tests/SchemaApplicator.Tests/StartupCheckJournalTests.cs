using System.Net;
using System.Net.Sockets;
using Microsoft.Data.SqlClient;
using MyBank.SchemaApplicator.Tests.Support;
using MyBank.Testing;
using static MyBank.SchemaApplicator.Tests.Support.Scripts;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK3 R1, R3, R4 and R5: the start-up check reads the journal as each module login and compares it with the set.</summary>
public sealed class StartupCheckJournalTests
{
    private static readonly Script More =
        Of($"{ScriptSet.Carried.Count + 1:D4}_one_more.sql", "-- owner: database\nCREATE TABLE dbo.OneMore (Id int NOT NULL);\n");

    [Test]
    public async Task With_the_module_connection_strings_and_the_carried_set_it_passes_and_changes_nothing()
    {
        await using var database = await TestRun.FreshDatabase();
        var administrator = await AdministratorIn(database);
        var before = await Picture.Of(administrator);

        var outcome = await Check(database, ScriptSet.Carried);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.Passed));
        Assert.That(outcome.Problems, Is.Empty);
        Assert.That(outcome.ExitCode, Is.EqualTo(0));
        Assert.That(await Picture.Of(administrator), Is.EqualTo(before));
    }

    [Test]
    public async Task A_script_with_no_row_is_refused_once_and_named()
    {
        await using var database = await TestRun.FreshDatabase();

        var outcome = await Check(database, new ScriptSet([.. ScriptSet.Carried, More]));

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.Refused));
        Assert.That(outcome.ExitCode, Is.EqualTo(1));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain(More.FileName));
    }

    [Test]
    public async Task A_row_with_no_script_is_refused_and_named()
    {
        await using var database = await TestRun.FreshDatabase();
        await Applying.RunAsync(database.Owner, new ScriptSet([.. ScriptSet.Carried, More]), Logins.Real, TimeProvider.System);

        var outcome = await Check(database, ScriptSet.Carried);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.Refused));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain(More.FileName));
    }

    [Test]
    public async Task A_file_name_that_differs_is_refused_and_both_names_are_given()
    {
        await using var database = await TestRun.FreshDatabase();
        var first = ScriptSet.Carried[0];
        var renamed = new Script("0001_another_name.sql", first.Bytes);

        var outcome = await Check(database, new ScriptSet([renamed, .. ScriptSet.Carried.Skip(1)]));

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.Refused));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain(first.FileName).And.Contain(renamed.FileName));
    }

    [Test]
    public async Task A_hash_that_differs_is_refused_and_the_script_is_named()
    {
        await using var database = await TestRun.FreshDatabase();

        var outcome = await Check(database, new ScriptSet([Changed(ScriptSet.Carried[0]), .. ScriptSet.Carried.Skip(1)]));

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.Refused));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain(ScriptSet.Carried[0].FileName));
    }

    [Test]
    public async Task A_row_whose_name_and_hash_both_differ_gives_two_problems()
    {
        await using var database = await TestRun.FreshDatabase();
        var first = ScriptSet.Carried[0];
        var renamedAndChanged = new Script("0001_another_name.sql", Changed(first).Bytes);

        var outcome = await Check(database, new ScriptSet([renamedAndChanged, .. ScriptSet.Carried.Skip(1)]));

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.Refused));
        Assert.That(outcome.Problems, Has.Count.EqualTo(2));
        Assert.That(outcome.Problems, Has.Some.Contain(first.FileName).And.Contain(renamedAndChanged.FileName));
        Assert.That(outcome.Problems, Has.Some.Contain("hash"));
    }

    [Test]
    public async Task Two_differences_are_both_reported()
    {
        await using var database = await TestRun.FreshDatabase();

        var outcome = await Check(database, new ScriptSet([Changed(ScriptSet.Carried[0]), .. ScriptSet.Carried.Skip(1), More]));

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.Refused));
        Assert.That(outcome.Problems, Has.Count.EqualTo(2));
        Assert.That(outcome.Problems, Has.Some.Contain(ScriptSet.Carried[0].FileName));
        Assert.That(outcome.Problems, Has.Some.Contain(More.FileName));
    }

    [Test]
    public async Task A_set_that_is_not_in_order_is_refused_before_anything_is_connected_to()
    {
        var port = FreeLoopbackPort();
        var strings = ModuleStrings(At(port, Logins.Real.Core), At(port, Logins.Real.Channels), At(port, Logins.Real.Payments));
        var missing = ScriptSet.Carried.Count + 1;
        var third = Of($"{missing + 1:D4}_third.sql", "-- owner: database\nCREATE TABLE dbo.Third (Id int NOT NULL);\n");

        var outcome = await StartupCheck.RunAsync(strings, new ScriptSet([.. ScriptSet.Carried, third]));

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.Refused));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain($"numbered {missing}"));
    }

    [Test]
    public async Task On_a_database_with_nothing_applied_each_module_login_gives_a_problem_with_an_error_number()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);

        var outcome = await Check(database, ScriptSet.Carried);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.Refused));
        Assert.That(outcome.Problems, Has.Count.EqualTo(3));
        var logins = Logins.Real;
        foreach (var login in new[] { logins.Core, logins.Channels, logins.Payments })
        {
            Assert.That(outcome.Problems, Has.One.Contain(login));
        }

        Assert.That(outcome.Problems, Has.All.Match(@"SQL Server error \d+"));
        AssertNoSecrets(outcome, database);
    }

    [Test]
    public async Task A_login_that_is_refused_is_named_with_the_error_number_and_the_others_give_no_problem()
    {
        await using var database = await TestRun.FreshDatabase();
        const string wrongPassword = "WrongPassword123";
        var payments = new SqlConnectionStringBuilder(database.Payments) { Password = wrongPassword }.ConnectionString;

        var outcome = await StartupCheck.RunAsync(ModuleStrings(database.Core, database.Channels, payments), ScriptSet.Carried);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.Refused));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain(Logins.Real.Payments).And.Contain("18456"));
        Assert.That(outcome.Problems[0], Does.Not.Contain(wrongPassword).And.Not.Contain(payments));
        AssertNoSecrets(outcome, database);
    }

    [Test]
    public async Task A_login_that_may_not_read_the_journal_is_named()
    {
        await using var database = await TestRun.FreshDatabase();
        await Sql.Execute(database.Owner, $"ALTER ROLE schema_journal_reader DROP MEMBER {Logins.Real.Core}");

        var outcome = await Check(database, ScriptSet.Carried);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.Refused));
        Assert.That(outcome.Problems, Has.Count.EqualTo(1));
        Assert.That(outcome.Problems[0], Does.Contain(Logins.Real.Core));
        AssertNoSecrets(outcome, database);
    }

    [Test]
    public async Task A_server_that_does_not_answer_gives_a_problem_for_each_login()
    {
        var port = FreeLoopbackPort();
        var logins = Logins.Real;
        var strings = ModuleStrings(At(port, logins.Core), At(port, logins.Channels), At(port, logins.Payments));

        var outcome = await StartupCheck.RunAsync(strings, ScriptSet.Carried);

        Assert.That(outcome.Result, Is.EqualTo(StartupCheckResult.Refused));
        Assert.That(outcome.Problems, Has.Count.EqualTo(3));
        foreach (var login in new[] { logins.Core, logins.Channels, logins.Payments })
        {
            Assert.That(outcome.Problems, Has.One.Contain(login));
        }

        Assert.That(outcome.Problems, Has.None.Contain("NotARealPassword1"));
    }

    /// <summary>MG5 R4: the migration tool composes the module core and no other.</summary>
    [Test]
    public async Task For_the_core_alone_the_journal_is_compared_in_the_same_way()
    {
        await using var database = await TestRun.FreshDatabase();

        var passed = await StartupCheck.RunAsCoreAsync(database.Core, ScriptSet.Carried);
        var refused = await StartupCheck.RunAsCoreAsync(database.Core, new ScriptSet([.. ScriptSet.Carried, More]));

        Assert.That((passed.Result, passed.Problems.Count), Is.EqualTo((StartupCheckResult.Passed, 0)));
        Assert.That((refused.Result, refused.Problems), Is.EqualTo((StartupCheckResult.Refused, (await Check(database, new ScriptSet([.. ScriptSet.Carried, More]))).Problems)));
    }

    private static Task<StartupCheckOutcome> Check(TestDatabase database, ScriptSet scripts) =>
        StartupCheck.RunAsync(ModuleStrings(database.Core, database.Channels, database.Payments), scripts);

    private static Dictionary<string, string?> ModuleStrings(string core, string channels, string payments) => new()
    {
        ["Core"] = core,
        ["Channels"] = channels,
        ["Payments"] = payments,
    };

    private static async Task<string> AdministratorIn(TestDatabase database) =>
        Sql.To((await TestRun.Server()).AdministratorConnectionString, database.Name);

    /// <summary>The script with one character changed: the case of the first letter on its second line.</summary>
    private static Script Changed(Script script)
    {
        var bytes = script.Bytes.ToArray();
        var index = Array.IndexOf(bytes, (byte)'\n') + 1;
        while (!char.IsAsciiLetter((char)bytes[index]))
        {
            index++;
        }

        bytes[index] ^= 0x20;
        return new Script(script.FileName, bytes);
    }

    private static string At(int port, string login) => new SqlConnectionStringBuilder
    {
        DataSource = $"tcp:127.0.0.1,{port}",
        InitialCatalog = "MyBank",
        UserID = login,
        Password = "NotARealPassword1",
        ConnectTimeout = 3,
        TrustServerCertificate = true,
    }.ConnectionString;

    private static int FreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static void AssertNoSecrets(StartupCheckOutcome outcome, TestDatabase database)
    {
        foreach (var connectionString in new[] { database.Core, database.Channels, database.Payments })
        {
            var password = new SqlConnectionStringBuilder(connectionString).Password;
            Assert.That(outcome.Problems, Has.None.Contain(password).And.None.Contain(connectionString));
        }
    }
}
