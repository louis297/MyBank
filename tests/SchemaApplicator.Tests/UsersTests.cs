using MyBank.SchemaApplicator.Tests.Support;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R17 and R18: users and role memberships for the module logins.</summary>
public sealed class UsersTests
{
    [Test]
    public async Task Each_module_login_gets_a_user_that_is_a_member_of_its_role_and_of_the_journal_reader_only()
    {
        await using var names = await OwnNames.Make();

        var report = await names.ProvisionAndApplyTheFullSet();

        var logins = names.Logins;
        Assert.That(report.Skip(5), Is.EqualTo(new[]
        {
            $"created the user {logins.Core}",
            $"added {logins.Core} to core_module",
            $"added {logins.Core} to schema_journal_reader",
            $"created the user {logins.Channels}",
            $"added {logins.Channels} to channels_module",
            $"added {logins.Channels} to schema_journal_reader",
            $"created the user {logins.Payments}",
            $"added {logins.Payments} to payments_module",
            $"added {logins.Payments} to schema_journal_reader",
        }));
        Assert.That(await Memberships(names), Is.EqualTo(new[]
        {
            $"{logins.Channels} | {logins.Channels} | channels_module",
            $"{logins.Channels} | {logins.Channels} | schema_journal_reader",
            $"{logins.Core} | {logins.Core} | core_module",
            $"{logins.Core} | {logins.Core} | schema_journal_reader",
            $"{logins.Payments} | {logins.Payments} | payments_module",
            $"{logins.Payments} | {logins.Payments} | schema_journal_reader",
        }));
    }

    [Test]
    public async Task A_user_that_exists_without_one_of_its_memberships_gets_it_and_nothing_else_changes()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionAndApplyTheFullSet();
        var before = await Picture.Of(names.AdministratorInDatabase);
        await Sql.Execute(names.AdministratorInDatabase, $"ALTER ROLE schema_journal_reader DROP MEMBER [{names.Logins.Channels}]");

        var report = await names.Apply(Scripts.FullSet());

        Assert.That(report, Is.EqualTo(new[] { $"added {names.Logins.Channels} to schema_journal_reader" }));
        Assert.That(await Picture.Of(names.AdministratorInDatabase), Is.EqualTo(before));
    }

    [Test]
    public async Task A_second_run_adds_nothing()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionAndApplyTheFullSet();
        var before = await Picture.Of(names.AdministratorInDatabase);

        var report = await names.Apply(Scripts.FullSet());

        Assert.That(report, Is.Empty);
        Assert.That(await Picture.Of(names.AdministratorInDatabase), Is.EqualTo(before));
    }

    [Test]
    public async Task When_a_module_login_does_not_exist_applying_fails_and_names_it_and_the_scripts_stay_applied()
    {
        await using var names = await OwnNames.Make();
        await names.Provision();
        await Sql.Execute(names.Administrator, $"DROP LOGIN [{names.Logins.Payments}]");

        var failure = await Assert.ThrowsAsync<SchemaApplicatorException>(() => names.Apply(Scripts.FullSet()));

        Assert.That(failure!.Message, Does.Contain(names.Logins.Payments));
        Assert.That(await ApplyingTests.Journal(names), Has.Count.EqualTo(5));
    }

    [Test]
    public async Task Applying_succeeds_with_the_owner_connection_string_and_nothing_else()
    {
        await using var names = await OwnNames.Make();
        await names.Provision();

        var report = await Applying.RunAsync(names.Owner, Scripts.FullSet(), names.Logins, FixedTime.Example);

        Assert.That(report, Has.Count.EqualTo(14));
    }

    private static Task<IReadOnlyList<string>> Memberships(OwnNames names) =>
        Sql.Rows(names.AdministratorInDatabase, """
            SELECT member.name, SUSER_SNAME(member.sid), role.name
            FROM sys.database_role_members AS rm
            JOIN sys.database_principals AS role ON role.principal_id = rm.role_principal_id
            JOIN sys.database_principals AS member ON member.principal_id = rm.member_principal_id
            WHERE member.name <> 'dbo'
            ORDER BY 1, 3
            """);
}
