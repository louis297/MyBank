using Microsoft.Data.SqlClient;
using MyBank.SchemaApplicator;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>SK2 R25, R26 and R27: the test databases Testing hands out.</summary>
public sealed class TestDatabaseTests
{
    [Test]
    public void The_four_passwords_worked_out_from_one_administrator_password_are_the_same_every_time()
    {
        var first = TestPasswords.For("Admin'Pass1").All;
        var second = TestPasswords.For("Admin'Pass1").All;

        Assert.That(second, Is.EqualTo(first));
    }

    [Test]
    public void Another_administrator_password_gives_four_others_and_no_two_of_the_four_are_equal()
    {
        var one = TestPasswords.For("Admin'Pass1").All;
        var other = TestPasswords.For("Admin'Pass2").All;

        Assert.That(one, Is.Unique);
        Assert.That(other, Is.Unique);
        Assert.That(one.Intersect(other), Is.Empty);
    }

    [Test]
    public void Each_password_has_what_SQL_Server_policy_asks_for()
    {
        foreach (var password in TestPasswords.For("x").All)
        {
            Assert.That(password, Has.Length.GreaterThanOrEqualTo(8));
            Assert.That(password.Any(char.IsUpper) && password.Any(char.IsLower) && password.Any(char.IsDigit), Is.True, password);
            Assert.That(password.Any(c => !char.IsLetterOrDigit(c)), Is.True, password);
        }
    }

    [Test]
    public async Task A_connection_string_handed_out_keeps_the_administrators_settings_and_differs_in_user_password_and_database()
    {
        var server = await TestRun.Server();
        var admin = new SqlConnectionStringBuilder(server.AdministratorConnectionString);

        var handedOut = new SqlConnectionStringBuilder(server.ConnectionStringFor("someone", "Pw'1]x", "SomeDatabase"));

        Assert.That(handedOut.UserID, Is.EqualTo("someone"));
        Assert.That(handedOut.Password, Is.EqualTo("Pw'1]x"));
        Assert.That(handedOut.InitialCatalog, Is.EqualTo("SomeDatabase"));
        Assert.That(handedOut.TrustServerCertificate, Is.EqualTo(admin.TrustServerCertificate));
        admin.UserID = handedOut.UserID;
        admin.Password = handedOut.Password;
        admin.InitialCatalog = handedOut.InitialCatalog;
        Assert.That(handedOut.ConnectionString, Is.EqualTo(admin.ConnectionString));
    }

    [Test]
    public async Task The_shared_test_database_is_provisioned_with_the_carried_set_and_is_the_same_when_asked_for_twice()
    {
        var shared = await TestRun.SharedDatabase();
        var again = await TestRun.SharedDatabase();
        var admin = (await TestRun.Server()).AdministratorConnectionString;

        Assert.That(again.Name, Is.EqualTo(shared.Name));
        Assert.That(shared.Name, Does.Match("^MyBankTest_[0-9a-z]+$"));
        Assert.That(
            await Sql.Scalar(admin, $"""
                SELECT CONCAT(CAST(collation_name AS nvarchar(128)) COLLATE DATABASE_DEFAULT, N' ',
                              is_read_committed_snapshot_on, N' ',
                              CAST(snapshot_isolation_state_desc AS nvarchar(60)) COLLATE DATABASE_DEFAULT, N' ',
                              CAST(recovery_model_desc AS nvarchar(60)) COLLATE DATABASE_DEFAULT, N' ',
                              CAST(SUSER_SNAME(owner_sid) AS nvarchar(128)) COLLATE DATABASE_DEFAULT)
                FROM sys.databases WHERE name = N'{shared.Name}'
                """),
            Is.EqualTo("Latin1_General_100_CI_AS_SC 1 ON SIMPLE mybank_owner"));
        Assert.That(await Journal(shared), Is.EqualTo(ScriptSet.Carried.Select(script => $"{script.Number} {script.FileName} {Convert.ToHexString(script.Hash)}")));
    }

    [Test]
    public async Task A_fresh_test_database_is_another_than_the_shared_one_two_fresh_ones_differ_and_one_let_go_no_longer_exists()
    {
        var shared = await TestRun.SharedDatabase();
        var admin = (await TestRun.Server()).AdministratorConnectionString;

        var first = await TestRun.FreshDatabase();
        await using (var second = await TestRun.FreshDatabase())
        {
            Assert.That(new[] { shared.Name, first.Name, second.Name }, Is.Unique);
            Assert.That(await Journal(first), Has.Count.EqualTo(ScriptSet.Carried.Count));
        }

        await first.DisposeAsync();

        Assert.That(await Sql.Scalar(admin, $"SELECT DB_ID(N'{first.Name}')"), Is.Null);
    }

    [Test]
    public async Task A_fresh_test_database_asked_for_empty_has_no_journal_table_and_no_module_schema()
    {
        await using var empty = await TestRun.FreshDatabase(empty: true);

        Assert.That(await Sql.Scalar(empty.Owner, "SELECT OBJECT_ID(N'dbo.SchemaJournal')"), Is.Null);
        Assert.That(await Sql.Scalar(empty.Owner, "SELECT COUNT(*) FROM sys.schemas WHERE name IN (N'core', N'channels', N'payments')"), Is.EqualTo(0));
    }

    [Test]
    public async Task A_connection_as_each_module_login_works_as_that_login_and_cannot_create_a_table()
    {
        var shared = await TestRun.SharedDatabase();
        var cases = new[] { (shared.Core, "mybank_core", "core"), (shared.Channels, "mybank_channels", "channels"), (shared.Payments, "mybank_payments", "payments") };

        foreach (var (connectionString, login, schema) in cases)
        {
            Assert.That(await Sql.Scalar(connectionString, "SELECT SUSER_SNAME()"), Is.EqualTo(login));
            Assert.That(async () => await Sql.Scalar(connectionString, $"CREATE TABLE {schema}.Refused (Id int NOT NULL)"), Throws.InstanceOf<SqlException>());
        }

        Assert.That(await Sql.Scalar(shared.Owner, "SELECT SUSER_SNAME()"), Is.EqualTo("mybank_owner"));
    }

    [Test]
    public async Task Two_test_databases_on_one_server_share_the_four_logins()
    {
        await TestRun.SharedDatabase();
        var admin = (await TestRun.Server()).AdministratorConnectionString;
        var before = await Logins(admin);

        await using var fresh = await TestRun.FreshDatabase();

        Assert.That(before, Has.Count.EqualTo(4));
        Assert.That(await Logins(admin), Is.EqualTo(before));
    }

    [Test]
    public async Task The_shared_test_database_and_fresh_ones_asked_for_at_the_same_time_are_copies_of_one_template()
    {
        await using var databases = new TestDatabases(await TestRun.Server());

        var made = await Task.WhenAll(databases.Shared(), databases.Fresh(), databases.Fresh());

        var applied = new List<string>();
        foreach (var database in made)
        {
            applied.Add((string)(await Sql.Scalar(database.Core, "SELECT STRING_AGG(CONVERT(nvarchar(40), AppliedAt, 127), N' ') WITHIN GROUP (ORDER BY Number) FROM dbo.SchemaJournal"))!);
        }

        Assert.That(applied[0], Is.Not.Empty);
        Assert.That(applied.Distinct().Count(), Is.EqualTo(1), string.Join(Environment.NewLine, applied));
    }

    [Test]
    public async Task On_a_fresh_test_database_provisioning_and_applying_find_nothing_to_do()
    {
        var server = await TestRun.Server();
        await using var fresh = await TestRun.FreshDatabase();

        // Provisioning refuses a database whose settings or owner are not those of R8.
        var provisioned = await Provisioning.RunAsync(server.AdministratorConnectionString, fresh.Name, SchemaApplicator.Logins.Real, server.LoginPasswords);
        var applied = await Applying.RunAsync(fresh.Owner, ScriptSet.Carried, SchemaApplicator.Logins.Real, TimeProvider.System);

        Assert.That(provisioned, Is.Empty);
        Assert.That(applied, Is.Empty);
    }

    [Test]
    public async Task When_a_run_is_ended_the_backup_of_its_template_is_gone_from_the_server()
    {
        var server = await TestRun.Server();
        await using var databases = new TestDatabases(server);
        await databases.Fresh();
        var backup = databases.TemplateBackup;

        Assert.That(backup, Is.Not.Null);
        Assert.That(backup, Does.Match(@"MyBankTest_[0-9a-z]+\.bak$"));
        var exists = $"SELECT CAST(file_exists AS int) FROM sys.dm_os_file_exists(N'{backup}')";
        Assert.That(await Sql.Scalar(server.AdministratorConnectionString, exists), Is.EqualTo(1));

        await databases.DisposeAsync();

        Assert.That(await Sql.Scalar(server.AdministratorConnectionString, exists), Is.EqualTo(0));
    }

    [Test]
    public async Task When_a_run_is_ended_every_database_it_made_is_gone_and_one_already_dropped_is_not_an_error()
    {
        var server = await TestRun.Server();
        var databases = new TestDatabases(server);
        var shared = await databases.Shared();
        var kept = await databases.Fresh();
        var dropped = await databases.Fresh(empty: true);
        await Sql.Scalar(server.AdministratorConnectionString, $"""
            ALTER DATABASE [{dropped.Name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
            DROP DATABASE [{dropped.Name}];
            """);

        await databases.DisposeAsync();

        foreach (var name in new[] { shared.Name, kept.Name, dropped.Name })
        {
            Assert.That(await Sql.Scalar(server.AdministratorConnectionString, $"SELECT DB_ID(N'{name}')"), Is.Null, name);
        }
    }

    private static async Task<IReadOnlyList<string>> Journal(TestDatabase database)
    {
        await using var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT Number, Name, Hash FROM dbo.SchemaJournal ORDER BY Number", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add($"{reader.GetInt32(0)} {reader.GetString(1)} {Convert.ToHexString((byte[])reader.GetValue(2))}");
        }

        return rows;
    }

    /// <summary>
    /// Each of the four logins as its name, its sid and when it was created: a login made again would differ.
    /// Not modify_date: SQL Server changes it when a login fails or succeeds after a failure (the bad password
    /// count), and other test projects on the same server log in with a wrong password on purpose.
    /// </summary>
    private static async Task<IReadOnlyList<string>> Logins(string admin)
    {
        await using var connection = new SqlConnection(admin);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT CONCAT(name, ' ', CONVERT(varchar(100), sid, 2), ' ', CONVERT(varchar(30), create_date, 126))
            FROM sys.server_principals WHERE name IN (N'mybank_owner', N'mybank_core', N'mybank_channels', N'mybank_payments')
            ORDER BY name
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }
}
