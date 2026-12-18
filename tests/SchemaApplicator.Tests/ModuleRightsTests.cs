using MyBank.SchemaApplicator.Tests.Support;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R19 and R20: the first script, and what a module login can do.</summary>
public sealed class ModuleRightsTests
{
    private const int PermissionDenied = 229;
    private const int CreatePermissionDenied = 262;

    private static readonly string[] Inserts =
    [
        "INSERT INTO core.LedgerEntry (Id, Reference, BusinessDate, RecordedAt, Amount) VALUES ({0}, N'R{0}', '2026-12-19', '2026-12-19T00:00:00+00:00', 1)",
        "INSERT INTO channels.StatementEntry (Id, Text) VALUES ({0}, N'T')",
        "INSERT INTO payments.PaymentKind (Code, Name) VALUES (N'K{0}', N'Kind')",
    ];

    [Test]
    public async Task The_three_module_schemas_and_the_four_roles_exist()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionAndApplyTheFullSet();

        Assert.That(
            await Sql.Rows(names.AdministratorInDatabase,
                "SELECT name FROM sys.schemas WHERE name IN (N'core', N'channels', N'payments') ORDER BY name"),
            Is.EqualTo(new[] { "channels", "core", "payments" }));
        Assert.That(
            await Sql.Rows(names.AdministratorInDatabase,
                "SELECT name FROM sys.database_principals WHERE type = 'R' AND is_fixed_role = 0 AND name <> N'public' ORDER BY name"),
            Is.EqualTo(new[] { "channels_module", "core_module", "payments_module", "schema_journal_reader" }));
    }

    [Test]
    public async Task A_module_login_can_read_and_write_the_table_of_its_own_module()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionAndApplyTheFullSet();

        await Sql.Execute(names.Core, string.Format(System.Globalization.CultureInfo.InvariantCulture, Inserts[0], 1));
        Assert.That(await Sql.Scalar(names.Core, "SELECT COUNT(*) FROM core.LedgerEntry"), Is.EqualTo(1));
        Assert.That(await Sql.ErrorOf(names.Core, "UPDATE core.LedgerEntry SET Amount = 2 WHERE Id = 1"), Is.Null);
        Assert.That(await Sql.ErrorOf(names.Core, "DELETE FROM core.LedgerEntry WHERE Id = 1"), Is.Null);

        await Sql.Execute(names.Payments, string.Format(System.Globalization.CultureInfo.InvariantCulture, Inserts[2], 1));
        Assert.That(await Sql.Scalar(names.Payments, "SELECT COUNT(*) FROM payments.PaymentKind"), Is.EqualTo(3));
        Assert.That(await Sql.ErrorOf(names.Payments, "UPDATE payments.PaymentKind SET Name = N'K' WHERE Code = N'K1'"), Is.Null);
        Assert.That(await Sql.ErrorOf(names.Payments, "DELETE FROM payments.PaymentKind WHERE Code = N'K1'"), Is.Null);
    }

    [Test]
    public async Task For_channels_the_insert_and_the_select_work_and_the_update_and_the_delete_the_case_denies_are_refused()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionAndApplyTheFullSet();

        await Sql.Execute(names.Channels, string.Format(System.Globalization.CultureInfo.InvariantCulture, Inserts[1], 1));
        Assert.That(await Sql.Scalar(names.Channels, "SELECT COUNT(*) FROM channels.StatementEntry"), Is.EqualTo(1));
        Assert.That(await Sql.ErrorOf(names.Channels, "UPDATE channels.StatementEntry SET Text = N'U' WHERE Id = 1"), Is.EqualTo(PermissionDenied));
        Assert.That(await Sql.ErrorOf(names.Channels, "DELETE FROM channels.StatementEntry WHERE Id = 1"), Is.EqualTo(PermissionDenied));
    }

    [Test]
    public async Task A_module_login_cannot_read_or_write_a_table_of_another_module_schema()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionAndApplyTheFullSet();
        var logins = new[] { names.Core, names.Channels, names.Payments };
        var tables = new[] { "core.LedgerEntry", "channels.StatementEntry", "payments.PaymentKind" };

        for (var login = 0; login < 3; login++)
        {
            for (var table = 0; table < 3; table++)
            {
                if (login == table)
                {
                    continue;
                }

                Assert.That(await Sql.ErrorOf(logins[login], $"SELECT * FROM {tables[table]}"), Is.EqualTo(PermissionDenied), $"{login} selects {tables[table]}");
                var insert = string.Format(System.Globalization.CultureInfo.InvariantCulture, Inserts[table], 100 + login);
                Assert.That(await Sql.ErrorOf(logins[login], insert), Is.EqualTo(PermissionDenied), $"{login} inserts into {tables[table]}");
            }
        }
    }

    [Test]
    public async Task A_module_login_can_read_the_journal_and_cannot_write_it()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionAndApplyTheFullSet();

        foreach (var login in new[] { names.Core, names.Channels, names.Payments })
        {
            Assert.That(await Sql.Scalar(login, "SELECT COUNT(*) FROM dbo.SchemaJournal"), Is.EqualTo(5));
            Assert.That(
                await Sql.ErrorOf(login, "INSERT INTO dbo.SchemaJournal (Number, Name, Hash, AppliedAt) VALUES (9, N'x', 0x00, SYSDATETIMEOFFSET())"),
                Is.EqualTo(PermissionDenied));
            Assert.That(await Sql.ErrorOf(login, "UPDATE dbo.SchemaJournal SET Name = N'x'"), Is.EqualTo(PermissionDenied));
            Assert.That(await Sql.ErrorOf(login, "DELETE FROM dbo.SchemaJournal"), Is.EqualTo(PermissionDenied));
        }
    }

    [Test]
    public async Task A_module_login_cannot_create_alter_or_drop_anything()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionAndApplyTheFullSet();
        var cases = new[]
        {
            (names.Core, "core", "core.LedgerEntry"),
            (names.Channels, "channels", "channels.StatementEntry"),
            (names.Payments, "payments", "payments.PaymentKind"),
        };

        foreach (var (login, schema, table) in cases)
        {
            Assert.That(await Sql.ErrorOf(login, $"CREATE TABLE {schema}.Extra (Id int NOT NULL)"), Is.EqualTo(CreatePermissionDenied));
            Assert.That(await Sql.ErrorOf(login, $"ALTER TABLE {table} ADD Extra int NULL"), Is.Not.Null);
            Assert.That(await Sql.ErrorOf(login, $"DROP TABLE {table}"), Is.Not.Null);
            Assert.That(await Sql.ErrorOf(login, "CREATE SCHEMA extra"), Is.EqualTo(CreatePermissionDenied));
        }

        Assert.That(await ApplyingTests.TableExists(names, "core.LedgerEntry"), Is.True);
        Assert.That(
            await Sql.Scalar(names.AdministratorInDatabase, "SELECT COUNT(*) FROM sys.columns WHERE name = N'Extra'"),
            Is.EqualTo(0));
    }

    [Test]
    public async Task Core_module_has_the_same_rights_for_the_tables_of_both_core_projects()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionAndApplyTheFullSet();
        await Sql.Execute(names.Core, string.Format(System.Globalization.CultureInfo.InvariantCulture, Inserts[0], 1));

        await Sql.Execute(names.Core, "INSERT INTO core.AccountEntry (Id, LedgerEntryId) VALUES (1, 1)");
        Assert.That(await Sql.Scalar(names.Core, "SELECT COUNT(*) FROM core.AccountEntryView"), Is.EqualTo(1));
        Assert.That(await Sql.ErrorOf(names.Core, "UPDATE core.AccountEntry SET LedgerEntryId = 1 WHERE Id = 1"), Is.Null);
        Assert.That(await Sql.ErrorOf(names.Core, "DELETE FROM core.AccountEntry WHERE Id = 1"), Is.Null);
    }
}
