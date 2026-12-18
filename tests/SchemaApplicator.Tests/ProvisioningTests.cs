using MyBank.SchemaApplicator.Tests.Support;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R7 to R10: provisioning.</summary>
public sealed class ProvisioningTests
{
    [Test]
    public async Task On_a_server_with_none_of_the_logins_and_no_database_it_creates_all_five()
    {
        await using var names = await OwnNames.Make();

        var report = await names.Provision();

        Assert.That(report, Is.EqualTo(new[]
        {
            $"created the login {names.Logins.Owner}",
            $"created the login {names.Logins.Core}",
            $"created the login {names.Logins.Channels}",
            $"created the login {names.Logins.Payments}",
            $"created the database {names.Database}",
        }));
        AssertNoPassword(names, report);
    }

    [Test]
    public async Task Each_login_logs_in_with_its_password_the_owner_owns_the_database_and_no_login_is_in_a_server_role()
    {
        await using var names = await OwnNames.Make();

        await names.Provision();

        foreach (var (login, password) in names.Logins.All.Zip(names.Passwords.All))
        {
            Assert.That(await Sql.LogsIn(Sql.As(names.Administrator, login, password, "master")), Is.True, login);
        }

        Assert.That(
            await Sql.Scalar(names.Administrator, "SELECT SUSER_SNAME(owner_sid) FROM sys.databases WHERE name = @name", ("@name", names.Database)),
            Is.EqualTo(names.Logins.Owner));
        Assert.That(
            await Sql.Rows(names.Administrator, $"""
                SELECT member.name FROM sys.server_role_members AS rm
                JOIN sys.server_principals AS member ON member.principal_id = rm.member_principal_id
                WHERE member.name LIKE 'mybanktest[_]{names.Suffix}[_]%'
                """),
            Is.Empty);
    }

    [Test]
    public async Task The_database_has_the_collation_and_the_three_settings()
    {
        await using var names = await OwnNames.Make();

        await names.Provision();

        Assert.That(
            await Settings(names),
            Is.EqualTo($"{Provisioning.Collation} | True | ON | SIMPLE | {names.Logins.Owner}"));
    }

    [Test]
    public async Task A_second_run_gives_back_an_empty_report_and_changes_nothing()
    {
        await using var names = await OwnNames.Make();
        await names.Provision();
        var before = await ServerPicture(names);

        var report = await names.Provision();

        Assert.That(report, Is.Empty);
        Assert.That(await ServerPicture(names), Is.EqualTo(before));
    }

    [Test]
    public async Task A_login_that_exists_is_left_alone()
    {
        await using var names = await OwnNames.Make();
        await names.Provision();
        var otherPassword = OwnNames.NewPassword();

        var report = await Provisioning.RunAsync(
            names.Administrator, names.Database, names.Logins, names.Passwords with { Core = otherPassword });

        Assert.That(report, Is.Empty);
        Assert.That(await Sql.LogsIn(Sql.As(names.Administrator, names.Logins.Core, names.Passwords.Core, "master")), Is.True);
        Assert.That(await Sql.LogsIn(Sql.As(names.Administrator, names.Logins.Core, otherPassword, "master")), Is.False);
    }

    [TestCase("ALTER DATABASE {0} COLLATE Latin1_General_100_CS_AS", "the collation Latin1_General_100_CS_AS")]
    [TestCase("ALTER DATABASE {0} SET READ_COMMITTED_SNAPSHOT OFF WITH ROLLBACK IMMEDIATE", "READ_COMMITTED_SNAPSHOT off")]
    [TestCase("ALTER DATABASE {0} SET ALLOW_SNAPSHOT_ISOLATION OFF", "ALLOW_SNAPSHOT_ISOLATION off")]
    [TestCase("ALTER DATABASE {0} SET RECOVERY FULL", "the recovery model FULL")]
    [TestCase("ALTER AUTHORIZATION ON DATABASE::{0} TO sa", "the owner sa")]
    public async Task A_database_that_exists_with_one_difference_is_refused_and_left_as_it_was(string change, string named)
    {
        await using var names = await OwnNames.Make();
        await names.Provision();
        await Sql.Execute(names.Administrator, string.Format(System.Globalization.CultureInfo.InvariantCulture, change, $"[{names.Database}]"));
        var before = await Settings(names);

        var failure = await Assert.ThrowsAsync<SchemaApplicatorException>(names.Provision);

        Assert.That(failure!.Problems, Has.Count.EqualTo(1));
        Assert.That(failure.Problems[0], Does.Contain(names.Database).And.Contain(named));
        Assert.That(await Settings(names), Is.EqualTo(before));
        AssertNoPassword(names, failure.Problems);
    }

    [Test]
    public async Task A_database_with_two_differences_is_refused_with_both_named()
    {
        await using var names = await OwnNames.Make();
        await names.Provision();
        await Sql.Execute(names.Administrator, $"ALTER DATABASE [{names.Database}] SET RECOVERY FULL");
        await Sql.Execute(names.Administrator, $"ALTER DATABASE [{names.Database}] SET ALLOW_SNAPSHOT_ISOLATION OFF");

        var failure = await Assert.ThrowsAsync<SchemaApplicatorException>(names.Provision);

        Assert.That(failure!.Problems, Has.Count.EqualTo(2));
        Assert.That(failure.Message, Does.Contain("the recovery model FULL").And.Contain("ALLOW_SNAPSHOT_ISOLATION off"));
    }

    [Test]
    public async Task Two_runs_started_together_both_succeed_and_each_thing_is_created_once()
    {
        await using var names = await OwnNames.Make();

        var reports = await Task.WhenAll(names.Provision(), names.Provision());

        var entries = reports.SelectMany(report => report).ToList();
        Assert.That(entries, Has.Count.EqualTo(5));
        Assert.That(entries, Is.Unique);
        Assert.That(await Settings(names), Does.StartWith(Provisioning.Collation));
    }

    private static async Task<string> Settings(OwnNames names) =>
        (await Sql.Rows(names.Administrator, """
            SELECT collation_name, is_read_committed_snapshot_on, snapshot_isolation_state_desc,
                   recovery_model_desc, SUSER_SNAME(owner_sid)
            FROM sys.databases WHERE name = @name
            """, ("@name", names.Database))).Single();

    /// <summary>The test's logins and database, with when each was last changed.</summary>
    private static async Task<IReadOnlyList<string>> ServerPicture(OwnNames names)
    {
        var logins = await Sql.Rows(names.Administrator, $"""
            SELECT name, sid, create_date, modify_date FROM sys.server_principals
            WHERE name LIKE 'mybanktest[_]{names.Suffix}[_]%' ORDER BY name
            """);
        var database = await Sql.Rows(names.Administrator, """
            SELECT name, database_id, create_date, collation_name, is_read_committed_snapshot_on,
                   snapshot_isolation_state, recovery_model, owner_sid
            FROM sys.databases WHERE name = @name
            """, ("@name", names.Database));
        return [.. logins, .. database];
    }

    private static void AssertNoPassword(OwnNames names, IEnumerable<string> lines)
    {
        foreach (var password in names.Passwords.All)
        {
            Assert.That(lines, Has.None.Contains(password));
        }
    }
}
