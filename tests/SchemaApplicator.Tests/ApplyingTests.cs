using MyBank.SchemaApplicator.Tests.Support;
using static MyBank.SchemaApplicator.Tests.Support.Scripts;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>SK2 R11, R13, R14 and R16: applying new scripts.</summary>
public sealed class ApplyingTests
{
    [Test]
    public async Task On_a_database_with_no_journal_it_creates_the_journal_and_applies_the_small_set_in_order()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionForTheSmallSet();

        var report = await names.Apply(SmallSet());

        Assert.That(report.Take(3), Is.EqualTo(new[] { "applied 0001_first.sql", "applied 0002_second.sql", "applied 0003_third.sql" }));
        Assert.That(
            await Sql.Rows(names.AdministratorInDatabase, """
                SELECT c.name, t.name, c.max_length, c.is_nullable
                FROM sys.columns AS c JOIN sys.types AS t ON t.user_type_id = c.user_type_id
                WHERE c.object_id = OBJECT_ID(N'dbo.SchemaJournal') ORDER BY c.column_id
                """),
            Is.EqualTo(new[]
            {
                "Number | int | 4 | False",
                "Name | nvarchar | 200 | False",
                "Hash | binary | 32 | False",
                "AppliedAt | datetimeoffset | 10 | False",
            }));
        Assert.That(
            await Sql.Scalar(names.AdministratorInDatabase,
                "SELECT name FROM sys.key_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.SchemaJournal') AND type = 'PK'"),
            Is.EqualTo("PK_SchemaJournal"));
        Assert.That(await Journal(names), Is.EqualTo(Small.Select(JournalRow)));
        Assert.That(await TableExists(names, "dbo.SmallThird"), Is.True);
    }

    [Test]
    public async Task With_a_fourth_script_added_a_second_run_applies_only_the_fourth()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionForTheSmallSet();
        await names.Apply(SmallSet());
        var firstThree = await Journal(names);
        var later = new FixedTime(FixedTime.Example.Now.AddDays(1));

        var report = await names.Apply(SmallSet(SmallFourth), later);

        Assert.That(report.Where(entry => entry.StartsWith("applied ", StringComparison.Ordinal)), Is.EqualTo(new[] { "applied 0004_fourth.sql" }));
        Assert.That(await Journal(names), Is.EqualTo(firstThree.Append(JournalRow(SmallFourth, later.Now))));
    }

    [Test]
    public async Task A_script_whose_second_batch_must_be_first_in_its_batch_is_applied()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionForTheSmallSet();
        var script = Of("0001_schema.sql", "-- owner: database\nSELECT 1;\nGO\nCREATE SCHEMA batched;\nGO\n");

        await names.Apply(Set(script));

        Assert.That(await Sql.Scalar(names.AdministratorInDatabase, "SELECT SCHEMA_ID(N'batched')"), Is.Not.Null);
    }

    [Test]
    public async Task Scripts_that_split_in_every_allowed_way_are_applied()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionForTheSmallSet();
        var set = Set(
            Of("0001_lower.sql", "-- owner: database\nCREATE SCHEMA lower1;\ngo\nCREATE SCHEMA lower2;\n"),
            Of("0002_mixed.sql", "-- owner: database\nCREATE SCHEMA mixed1;\nGo\nCREATE SCHEMA mixed2;\n"),
            Of("0003_spaced.sql", "-- owner: database\nCREATE SCHEMA spaced1;\n \tGO\t \nCREATE SCHEMA spaced2;\n"),
            Of("0004_ends.sql", "-- owner: database\nCREATE SCHEMA ends1;\nGO\n"),
            Of("0005_twice.sql", "-- owner: database\nCREATE SCHEMA twice1;\nGO\nGO\nCREATE SCHEMA twice2;\n"));

        await names.Apply(set);

        Assert.That(
            await Sql.Rows(names.AdministratorInDatabase, "SELECT name FROM sys.schemas WHERE name LIKE '%[0-9]' ORDER BY name"),
            Is.EqualTo(new[] { "ends1", "lower1", "lower2", "mixed1", "mixed2", "spaced1", "spaced2", "twice1", "twice2" }));
        Assert.That(await Journal(names), Has.Count.EqualTo(5));
    }

    [Test]
    public async Task When_a_batch_fails_the_script_is_rolled_back_no_later_script_runs_and_earlier_scripts_stay()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionForTheSmallSet();
        var failing = Of(
            "0002_second.sql",
            "-- owner: database\nCREATE TABLE dbo.SmallSecond (Id int NOT NULL);\nGO\n\nINSERT INTO dbo.NoSuchTable (Id) VALUES (1);\n");
        var set = Set(Small[0], failing, Small[2]);

        var failure = await Assert.ThrowsAsync<SchemaApplicatorException>(() => names.Apply(set));

        Assert.That(await Journal(names), Is.EqualTo(new[] { JournalRow(Small[0]) }));
        Assert.That(await TableExists(names, "dbo.SmallFirst"), Is.True);
        Assert.That(await TableExists(names, "dbo.SmallSecond"), Is.False, "the first batch of the failed script is rolled back");
        Assert.That(await TableExists(names, "dbo.SmallThird"), Is.False, "the third script was not run");
        Assert.That(failure!.Message, Does.Contain("0002_second.sql"));
        Assert.That(failure.Message, Does.Contain("line 4"));
        Assert.That(failure.Message, Does.Contain("SQL Server error 208"));
        Assert.That(failure.Message, Does.Contain("NoSuchTable"));
    }

    [Test]
    public async Task When_no_script_is_new_a_second_run_gives_back_an_empty_report_and_the_picture_is_the_same()
    {
        await using var names = await OwnNames.Make();
        await names.ProvisionForTheSmallSet();
        await names.Apply(SmallSet());
        var before = await Picture.Of(names.AdministratorInDatabase);

        var report = await names.Apply(SmallSet(), new FixedTime(FixedTime.Example.Now.AddHours(1)));

        Assert.That(report, Is.Empty);
        Assert.That(await Picture.Of(names.AdministratorInDatabase), Is.EqualTo(before));
    }

    internal static Task<IReadOnlyList<string>> Journal(OwnNames names) =>
        Sql.Rows(names.AdministratorInDatabase, "SELECT Number, Name, Hash, AppliedAt FROM dbo.SchemaJournal ORDER BY Number");

    internal static string JournalRow(Script script) => JournalRow(script, FixedTime.Example.Now);

    internal static string JournalRow(Script script, DateTimeOffset appliedAt) =>
        $"{script.Number} | {script.FileName} | {Convert.ToHexString(script.Hash)} | {appliedAt.ToUniversalTime():O}";

    internal static async Task<bool> TableExists(OwnNames names, string table) =>
        await Sql.Scalar(names.AdministratorInDatabase, "SELECT OBJECT_ID(@table, N'U')", ("@table", table)) is not null;
}
