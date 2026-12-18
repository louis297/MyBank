using MyBank.SchemaApplicator.Tests.Support;
using MyBank.Testing;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R39: the carried set applies to an empty database, and applying it again changes nothing.</summary>
public sealed class RealScriptsTests
{
    [Test]
    public async Task The_carried_set_applied_to_an_empty_test_database_leaves_a_journal_that_is_the_set_and_a_second_run_changes_nothing()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        var server = await TestRun.Server();
        var administrator = Sql.To(server.AdministratorConnectionString, database.Name);

        await Applying.RunAsync(database.Owner, ScriptSet.Carried, Logins.Real, FixedTime.Example);

        Assert.That(
            await Sql.Rows(administrator, "SELECT Number, Name, Hash FROM dbo.SchemaJournal ORDER BY Number"),
            Is.EqualTo(ScriptSet.Carried.Select(script => $"{script.Number} | {script.FileName} | {Convert.ToHexString(script.Hash)}")));

        var before = await Picture.Of(administrator);
        var report = await Applying.RunAsync(database.Owner, ScriptSet.Carried, Logins.Real, TimeProvider.System);

        Assert.That(report, Is.Empty);
        Assert.That(await Picture.Of(administrator), Is.EqualTo(before));
    }
}
