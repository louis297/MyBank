using Microsoft.Data.SqlClient;
using MyBank.SchemaApplicator.Tests.Support;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R21: reset.</summary>
public sealed class ResetTests
{
    [Test]
    public async Task A_database_whose_journal_the_set_refuses_is_built_again_and_a_table_only_it_had_is_gone()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionAndApplyTheFullSet();
        await Sql.Execute(names.AdministratorInDatabase, "CREATE TABLE core.OnlyInTheOldDatabase (Id int NOT NULL)");
        await Sql.Execute(names.AdministratorInDatabase, "UPDATE dbo.SchemaJournal SET Hash = 0x00 WHERE Number = 3");
        await Assert.ThrowsAsync<SchemaApplicatorException>(() => names.Apply(Scripts.FullSet()));

        await names.Reset();

        Assert.That(await ApplyingTests.Journal(names), Is.EqualTo(Scripts.Full.Select(ApplyingTests.JournalRow)));
        Assert.That(await ApplyingTests.TableExists(names, "core.OnlyInTheOldDatabase"), Is.False);
        Assert.That(await names.Apply(Scripts.FullSet()), Is.Empty);
    }

    [Test]
    public async Task Reset_succeeds_while_another_connection_is_open_on_the_database_and_ends_it()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionAndApplyTheFullSet();
        await using var open = new SqlConnection(new SqlConnectionStringBuilder(names.Core) { Pooling = false, ConnectRetryCount = 0 }.ConnectionString);
        await open.OpenAsync();

        await names.Reset();

        await using var command = new SqlCommand("SELECT 1", open);
        Assert.That(async () => await command.ExecuteScalarAsync(), Throws.InstanceOf<SqlException>(), "the connection was ended");
        Assert.That(await ApplyingTests.Journal(names), Has.Count.EqualTo(5));
    }

    [Test]
    public async Task Reset_of_a_database_that_does_not_exist_builds_it()
    {
        await using var names = await OwnNames.Make();

        var report = await names.Reset();

        Assert.That(report, Does.Contain($"created the database {names.Database}"));
        Assert.That(await ApplyingTests.Journal(names), Has.Count.EqualTo(5));
    }

    [Test]
    public async Task The_four_logins_are_the_same_before_and_after()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionAndApplyTheFullSet();
        var before = await names.LoginsOnTheServer();

        var report = await names.Reset();

        Assert.That(await names.LoginsOnTheServer(), Is.EqualTo(before));
        Assert.That(report, Has.None.StartsWith("created the login"));
        Assert.That(report[0], Is.EqualTo($"dropped the database {names.Database}"));
    }
}
