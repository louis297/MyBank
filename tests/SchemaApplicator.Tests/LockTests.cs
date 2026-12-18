using Microsoft.Data.SqlClient;
using MyBank.SchemaApplicator.Tests.Support;
using static MyBank.SchemaApplicator.Tests.Support.Scripts;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R15: two applying runs on one database do not interleave.</summary>
public sealed class LockTests
{
    [Test]
    public async Task While_another_connection_holds_the_lock_a_run_with_a_limit_of_one_second_stops_with_nothing_changed()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionForTheSmallSet();
        await using var holder = new SqlConnection(names.AdministratorInDatabase);
        await holder.OpenAsync();
        await using (var take = new SqlCommand(
            "EXEC sys.sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Session'", holder))
        {
            take.Parameters.AddWithValue("@resource", Applying.LockResource);
            await take.ExecuteNonQueryAsync();
        }

        var before = await Picture.Of(names.AdministratorInDatabase);

        var failure = await Assert.ThrowsAsync<SchemaApplicatorException>(
            () => names.Apply(SmallSet(), lockLimit: TimeSpan.FromSeconds(1)));

        Assert.That(failure!.Message, Does.Contain("lock").And.Contain("held"));
        Assert.That(await Picture.Of(names.AdministratorInDatabase), Is.EqualTo(before));
    }

    [Test]
    public async Task Two_runs_started_together_on_a_database_with_no_journal_both_succeed_and_apply_each_script_once()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionForTheSmallSet();

        await Task.WhenAll(names.Apply(SmallSet()), names.Apply(SmallSet()));

        Assert.That(await ApplyingTests.Journal(names), Is.EqualTo(Small.Select(ApplyingTests.JournalRow)));
    }
}
