using Microsoft.Data.SqlClient;
using MyBank.Channels.Tests.Support;
using MyBank.Payments.Store;
using ChannelFigures = MyBank.Channels.Store.StoreFiguresReading;
using PaymentFigures = MyBank.Payments.Store.StoreFiguresReading;
using MyBank.Platform;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CO2 R25 and R26: the store figures of the channel store, and when two databases have the same. Each test is on databases of its own.</summary>
public sealed class StoreFiguresTests
{
    [Test]
    public async Task Every_table_of_the_schema_is_there_by_name_with_its_number_of_rows_and_a_digest()
    {
        await using var bank = await Filled();

        var figures = await Figures(bank.Store);

        Assert.That(figures.Schema, Is.EqualTo("channels"));
        Assert.That(figures.Tables.Select(table => table.Name), Is.EqualTo(await Names(bank.Store)));
        Assert.That(figures.Tables.Select(table => table.Digest), Has.All.Match("^[0-9a-f]{64}$"));
        Assert.That(
            figures.Tables.Where(table => table.Rows > 0).Select(table => (table.Name, table.Rows)),
            Is.EqualTo(new[] { ("AcceptedBusinessDate", 1L), ("BackendBalanceCheck", 2L), ("Feed", 2L), ("StatementDay", 6L), ("StatementEntry", 3L) }));
    }

    [Test]
    public async Task A_restore_of_a_backup_has_the_figures_of_its_source_in_both_stores()
    {
        await using var bank = await Filled();
        await bank.Payments.Booked(Account());
        await using var copy = await TestRun.RestoredCopy(bank.Database);

        var payments = (await new PaymentFigures(PaymentsStore.Contexts(bank.Database.Payments)).Read(CancellationToken.None)).Tables;

        Assert.That((await Figures(copy.Channels)).Tables, Is.EqualTo((await Figures(bank.Store)).Tables));
        Assert.That((await new PaymentFigures(PaymentsStore.Contexts(copy.Payments)).Read(CancellationToken.None)).Tables, Is.EqualTo(payments));
        Assert.That(payments.Sum(table => table.Rows), Is.Positive);
    }

    [TestCase("StatementEntry", "UPDATE channels.StatementEntry SET Amount = Amount + 0.0001 WHERE FeedId = 1 AND SequenceNumber = 2", TestName = "A changed amount changes the digest of its table and of no other")]
    [TestCase("StatementEntry", "UPDATE channels.StatementEntry SET AppendedAt = DATEADD(nanosecond, 100, AppendedAt) WHERE FeedId = 1 AND SequenceNumber = 2", TestName = "An instant that is changed by its smallest part changes the digest of its table and of no other")]
    [TestCase("StatementEntry", "UPDATE channels.StatementEntry SET Reference = N'' WHERE FeedId = 1 AND SequenceNumber = 2", TestName = "An empty text in place of none changes the digest of its table and of no other")]
    [TestCase("StatementEntry", "UPDATE one SET SourceId = other.SourceId FROM channels.StatementEntry AS one JOIN channels.StatementEntry AS other ON other.FeedId = 1 AND one.FeedId = 1 AND other.SequenceNumber = 3 - one.SequenceNumber", TestName = "Two rows whose values were exchanged change the digest of their table and of no other")]
    [TestCase("AcceptedBusinessDate", "INSERT INTO channels.AcceptedBusinessDate (BusinessDate, AcceptedAt) VALUES ('2026-12-09', '2026-12-23T00:00:00+00:00')", TestName = "A row more changes the digest of its table and of no other")]
    [TestCase("BackendBalanceCheck", "DELETE FROM channels.BackendBalanceCheck WHERE FeedId = 2", TestName = "A row less changes the digest of its table and of no other")]
    public async Task One_change_changes_one_digest(string table, string change)
    {
        await using var bank = await Filled();
        var before = (await Figures(bank.Store)).Tables;

        // As an administrator: some of these no login of the bank may do, and a constraint or an index of the table may forbid it on the way.
        await using (var connection = new SqlConnection(new SqlConnectionStringBuilder((await TestRun.Server()).AdministratorConnectionString) { InitialCatalog = bank.Database.Name }.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new SqlCommand($"ALTER TABLE channels.[{table}] NOCHECK CONSTRAINT ALL; {change};", connection);
            await command.ExecuteNonQueryAsync();
        }

        var after = (await Figures(bank.Store)).Tables;

        Assert.That(after.Except(before).Select(one => one.Name), Is.EqualTo(new[] { table }));
        Assert.That(after.Single(one => one.Name == table).Digest, Is.Not.EqualTo(before.Single(one => one.Name == table).Digest));
    }

    [Test]
    public async Task A_carry_over_changes_the_figures_of_the_feeds_and_of_their_carry_overs_alone()
    {
        await using var bank = await Filled();
        var before = await Figures(bank.Store);

        await bank.CarriedOver();

        Assert.That((await Figures(bank.Store)).Tables.Except(before.Tables).Select(table => table.Name), Is.EqualTo(new[] { "Feed", "FeedCarryOver" }));
    }

    [Test]
    public async Task The_operator_route_gives_them()
    {
        await using var bank = await Filled();
        await using var program = await OperatorRouteProgram.Start(bank.Store);

        var (status, _, body) = await program.Get("/operator/channels/store-figures");

        Assert.That(status, Is.EqualTo(System.Net.HttpStatusCode.OK), body);
        var tables = (await Figures(bank.Store)).Tables.Select(table => $$"""{"name":"{{table.Name}}","rows":{{table.Rows}},"digest":"{{table.Digest}}"}""");
        Assert.That(body, Is.EqualTo($$"""{"schema":"channels","tables":[{{string.Join(',', tables)}}]}"""));
    }

    /// <summary>A bank with two feeds, of three entries together.</summary>
    private static async Task<TwoBackends> Filled()
    {
        var bank = await TwoBackends.Start();
        await bank.Feed("NZD", 100m, -30m);
        await bank.Feed("USD", 50m);
        return bank;
    }

    private static Task<SchemaFigures> Figures(string store) => new ChannelFigures(Contexts(store)).Read(CancellationToken.None);

    private static async Task<IReadOnlyList<string>> Names(string store)
    {
        await using var connection = new SqlConnection(store);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT name FROM sys.tables WHERE schema_id = SCHEMA_ID(N'channels')", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var names = new List<string>();
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return [.. names.Order(StringComparer.Ordinal)];
    }
}
