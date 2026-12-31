using MyBank.SchemaApplicator.Tests.Support;
using MyBank.Testing;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>MG5 R9: what the database keeps of the record of a batch, whatever the code does. The rows are written by hand, as the module login.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class BatchScriptTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const string At = "'2026-12-06T02:00:00+00:00'";

    /// <summary>64 hexadecimal digits in lower case, as a SHA-256 is written.</summary>
    private const string Package = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private TestDatabase? _made;

    private TestDatabase Database => _made ?? throw new InvalidOperationException("The test made no database.");

    [SetUp]
    public async Task MakeADatabase() => _made = await TestRun.FreshDatabase();

    [TearDown]
    public async Task LetTheDatabaseGo()
    {
        if (_made is not null)
        {
            await _made.DisposeAsync();
        }
    }

    [Test]
    public async Task The_script_comes_after_that_of_the_opening_accrued_interest() =>
        Assert.That(
            await Sql.Rows(Database.Owner, "SELECT Number, Name FROM dbo.SchemaJournal WHERE Number BETWEEN 32 AND 33 ORDER BY Number"),
            Is.EqualTo(new[] { "32 | 0032_opening_accrued_interest.sql", "33 | 0033_batches.sql" }));

    [Test]
    public async Task A_batch_is_begun_once_and_ends_once_and_nothing_changes_either()
    {
        Assert.That(await ErrorOf(Begun()), Is.Null);
        Assert.That(await ErrorOf(Ended()), Is.Null);

        Assert.That(
            await Sql.Rows(Database.Core, "SELECT BatchNumber, Package, CONCAT(AsAt, ' ', BegunOn, ' ', BegunBy) FROM core.BatchBegun"),
            Is.EqualTo(new[] { $"1 | {Package} | 2026-12-05 2026-12-06 load" }));
        Assert.That(await Sql.Rows(Database.Core, "SELECT BatchNumber, CONCAT(EndedOn, ' ', EndedBy) FROM core.BatchEnded"), Is.EqualTo(new[] { "1 | 2026-12-06 load" }));
        Assert.That(await ErrorOf(Begun(package: new string('f', 64))), Is.EqualTo(KeyBroken), "a second beginning of the batch");
        Assert.That(await ErrorOf(Ended()), Is.EqualTo(KeyBroken), "a second end of the batch");
        foreach (var (table, column) in new[] { ("BatchBegun", "BegunBy"), ("BatchEnded", "EndedBy") })
        {
            Assert.That(await ErrorOf($"UPDATE core.{table} SET {column} = N'another'"), Is.EqualTo(PermissionDenied), $"update {table}");
            Assert.That(await ErrorOf($"DELETE FROM core.{table}"), Is.EqualTo(PermissionDenied), $"delete {table}");
        }
    }

    [Test]
    public async Task What_the_record_of_a_batch_does_not_take()
    {
        Assert.That(await ErrorOf(Begun(batch: 999_999)), Is.Null, "the last batch number");
        await IsRefused(Begun(batch: 0), "a batch 0");
        await IsRefused(Begun(batch: 1_000_000), "a batch 1,000,000");
        await IsRefused(Begun(package: Package[1..]), "a package of 63 digits");
        await IsRefused(Begun(package: "A" + Package[1..]), "a package with a capital letter");
        await IsRefused(Begun(package: "g" + Package[1..]), "a package with a letter that is no digit");
        await IsRefused(Begun(by: string.Empty), "a batch that nobody began");
        await IsRefused(Ended(), "the end of a batch that was not begun");

        await Sql.Execute(Database.Core, Begun());

        await IsRefused(Ended(on: "2026-12-05"), "an end on the day as at");
        await IsRefused(Ended(on: "2026-12-07"), "an end two days after the day as at");
        await IsRefused(Ended(by: string.Empty), "an end that nobody asked for");
        Assert.That(await ErrorOf(Ended()), Is.Null, "an end on the business date on which it was begun");
    }

    private Task<int?> ErrorOf(string statement) => Sql.ErrorOf(Database.Core, statement);

    private async Task IsRefused(string statement, string what) => Assert.That(await ErrorOf(statement), Is.EqualTo(ConstraintBroken), what);

    private static string Begun(int batch = 1, string package = Package, string by = "load") =>
        $"INSERT INTO core.BatchBegun (BatchNumber, Package, AsAt, BegunBy, BegunAt) VALUES ({batch}, N'{package}', '2026-12-05', N'{by}', {At})";

    private static string Ended(string on = "2026-12-06", string by = "load") =>
        $"INSERT INTO core.BatchEnded (BatchNumber, EndedOn, EndedBy, EndedAt) VALUES (1, '{on}', N'{by}', {At})";
}
