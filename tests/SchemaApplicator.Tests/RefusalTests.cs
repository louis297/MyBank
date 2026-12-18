using MyBank.SchemaApplicator.Tests.Support;
using static MyBank.SchemaApplicator.Tests.Support.Scripts;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R12: what applying refuses. Each refusal changes nothing, and a new script is not applied.</summary>
public sealed class RefusalTests
{
    [Test]
    public async Task A_set_that_is_not_in_order_is_refused()
    {
        await using var names = await Applied();
        var set = Set([.. Small, Of("0005_fifth.sql", "-- owner: database\nCREATE TABLE dbo.SmallFifth (Id int NOT NULL);\n")]);

        var failure = await AssertRefused(names, set);

        Assert.That(failure.Message, Does.Contain("no script is numbered 4"));
    }

    [Test]
    public async Task A_journal_that_holds_a_script_numbered_above_the_last_of_the_set_is_refused()
    {
        await using var names = await Applied();

        var failure = await AssertRefused(names, Set(Small[0], Small[1]));

        Assert.That(failure.Message, Does.Contain("0003_third.sql"));
    }

    [Test]
    public async Task A_file_name_that_differs_from_the_journal_for_its_number_is_refused()
    {
        await using var names = await Applied();
        var renamed = new Script("0002_renamed.sql", Small[1].Bytes);

        var failure = await AssertRefused(names, Set(Small[0], renamed, Small[2], SmallFourth));

        Assert.That(failure.Message, Does.Contain("0002_second.sql").And.Contain("0002_renamed.sql"));
    }

    [Test]
    public async Task A_hash_that_differs_from_the_journal_is_refused_and_the_script_is_named()
    {
        await using var names = await Applied();
        var changed = Of("0002_second.sql", "-- owner: database\nCREATE TABLE dbo.SmallSecond (Id bigint NOT NULL);\n");

        var failure = await AssertRefused(names, Set(Small[0], changed, Small[2], SmallFourth));

        Assert.That(failure.Problems, Has.Count.EqualTo(1));
        Assert.That(failure.Problems[0], Does.Contain("0002_second.sql").And.Contain(Convert.ToHexString(Small[1].Hash)));
    }

    [Test]
    public async Task A_row_missing_from_the_middle_of_the_journal_is_refused()
    {
        await using var names = await Applied();
        await Sql.Execute(names.AdministratorInDatabase, "DELETE FROM dbo.SchemaJournal WHERE Number = 2");

        var failure = await AssertRefused(names, SmallSet(SmallFourth));

        Assert.That(failure.Message, Does.Contain("0002_second.sql"));
    }

    [Test]
    public async Task Two_scripts_that_differ_are_both_named()
    {
        await using var names = await Applied();
        var first = Of("0001_first.sql", "-- owner: database\nCREATE TABLE dbo.SmallFirst (Id bigint NOT NULL);\n");
        var third = Of("0003_third.sql", "-- owner: database\nCREATE TABLE dbo.SmallThird (Id bigint NOT NULL);\n");

        var failure = await AssertRefused(names, Set(first, Small[1], third, SmallFourth));

        Assert.That(failure.Problems, Has.Count.EqualTo(2));
        Assert.That(failure.Problems[0], Does.Contain("0001_first.sql"));
        Assert.That(failure.Problems[1], Does.Contain("0003_third.sql"));
    }

    [Test]
    public async Task A_set_that_is_not_in_order_applied_to_a_database_with_no_journal_creates_no_journal()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionForTheSmallSet();

        await Assert.ThrowsAsync<SchemaApplicatorException>(() => names.Apply(Set(Small[0], Small[2])));

        Assert.That(await Sql.Scalar(names.AdministratorInDatabase, "SELECT OBJECT_ID(N'dbo.SchemaJournal')"), Is.Null);
        Assert.That(await ApplyingTests.TableExists(names, "dbo.SmallFirst"), Is.False);
    }

    /// <summary>A database with the small set applied.</summary>
    private static async Task<OwnNames> Applied()
    {
        var names = await OwnNames.Make();
        await names.ProvisionForTheSmallSet();
        await names.Apply(SmallSet());
        return names;
    }

    private static async Task<SchemaApplicatorException> AssertRefused(OwnNames names, ScriptSet set)
    {
        var before = await Picture.Of(names.AdministratorInDatabase);

        var failure = await Assert.ThrowsAsync<SchemaApplicatorException>(() => names.Apply(set));

        Assert.That(await Picture.Of(names.AdministratorInDatabase), Is.EqualTo(before), "nothing changed");
        Assert.That(await ApplyingTests.TableExists(names, "dbo.SmallFourth"), Is.False, "the new script was not applied");
        Assert.That(await ApplyingTests.TableExists(names, "dbo.SmallFifth"), Is.False, "the new script was not applied");
        return failure!;
    }
}
