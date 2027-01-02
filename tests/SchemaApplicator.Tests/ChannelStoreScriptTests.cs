using System.Globalization;
using System.Security.Cryptography;
using MyBank.SchemaApplicator.Tests.Support;
using MyBank.Testing;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>CH2 R10 and R11, CH3 R27, CH8 R20, CH10 R42, CO2 R28: the tables of the channel store, what the module login may do, and what the database refuses.</summary>
public sealed class ChannelStoreScriptTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int UniqueKeyBroken = 2627;

    [Test]
    public async Task The_carried_set_gives_the_twelve_tables()
    {
        var database = await TestRun.SharedDatabase();

        Assert.That(
            await Sql.Rows(database.Channels, "SELECT name FROM sys.tables WHERE schema_id = SCHEMA_ID(N'channels') ORDER BY name"),
            Is.EqualTo(new[]
            {
                "AcceptedBusinessDate", "AccountWithdrawal", "BackendBalanceCheck", "BusinessDateJump", "CorporateCustomer", "CorporateCustomerAccount",
                "Credential", "Feed", "FeedCarryOver", "FeedWithdrawal", "StatementDay", "StatementEntry",
            }));
    }

    [Test]
    public async Task The_script_of_the_withdrawals_numbers_the_givings_that_are_there_and_leaves_each_following_none()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        var before = ScriptSet.Carried.Where(script => script.Number <= 10).ToList();
        await Applying.RunAsync(database.Owner, new ScriptSet([.. before]), Logins.Real, FixedTime.Example);
        await Sql.Execute(database.Channels, "INSERT INTO channels.CorporateCustomer (CorporateCustomerId, MadeAt, MadeBy) VALUES (N'first', '2026-12-22T00:00:00+00:00', N'local')");
        foreach (var feed in new[] { await Feed(database.Channels), await Feed(database.Channels) })
        {
            await Sql.Execute(database.Channels, $"INSERT INTO channels.CorporateCustomerAccount (FeedId, CorporateCustomerId, GivenAt, GivenBy) VALUES ({feed}, N'first', '2026-12-22T00:00:00+00:00', N'local')");
        }

        await Applying.RunAsync(database.Owner, ScriptSet.Carried, Logins.Real, FixedTime.Example);

        Assert.That(
            await Sql.Rows(database.Channels, "SELECT GivingId, FeedId, Follows FROM channels.CorporateCustomerAccount ORDER BY FeedId"),
            Is.EqualTo(new[] { "1 | 1 | NULL", "2 | 2 | NULL" }));
    }

    [Test]
    public async Task The_script_of_the_backends_gives_each_feed_that_has_an_entry_the_backend_of_its_first_and_leaves_the_others_with_none()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        var before = ScriptSet.Carried.Where(script => script.Number <= 33).ToList();
        await Applying.RunAsync(database.Owner, new ScriptSet([.. before]), Logins.Real, FixedTime.Example);
        var (with, without) = (await Feed(database.Channels), await Feed(database.Channels));
        await Entry(database.Channels, with, 1, Hex());
        await Entry(database.Channels, with, 2, Hex(), source: "2");

        await Applying.RunAsync(database.Owner, ScriptSet.Carried, Logins.Real, FixedTime.Example);

        Assert.That(
            await Sql.Rows(database.Channels, "SELECT FeedId, Backend FROM channels.Feed ORDER BY FeedId"),
            Is.EqualTo(new[] { $"{with} | canned", $"{without} | NULL" }));
        Assert.That(await Sql.Scalar(database.Channels, "SELECT COUNT(*) FROM channels.FeedCarryOver"), Is.Zero);
    }

    [Test]
    public async Task The_module_login_inserts_and_never_updates_or_deletes_an_entry_or_a_check()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await Feed(database.Channels);
        await Entry(database.Channels, feed, 1, Hex());
        await Check(database.Channels, feed);

        Assert.That(await Sql.ErrorOf(database.Channels, $"UPDATE channels.StatementEntry SET Kind = N'tax' WHERE FeedId = {feed}"), Is.EqualTo(PermissionDenied));
        Assert.That(await Sql.ErrorOf(database.Channels, $"DELETE FROM channels.StatementEntry WHERE FeedId = {feed}"), Is.EqualTo(PermissionDenied));
        Assert.That(await Sql.ErrorOf(database.Channels, $"UPDATE channels.BackendBalanceCheck SET BackendBalance = 2 WHERE FeedId = {feed}"), Is.EqualTo(PermissionDenied));
        Assert.That(await Sql.ErrorOf(database.Channels, $"DELETE FROM channels.BackendBalanceCheck WHERE FeedId = {feed}"), Is.EqualTo(PermissionDenied));
    }

    [Test]
    public async Task The_module_login_updates_a_feed_and_never_deletes_one()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await Feed(database.Channels);
        await Entry(database.Channels, feed, 1, Hex());

        Assert.That(await Sql.ErrorOf(database.Channels, $"UPDATE channels.Feed SET LastSequenceNumber = 1, ServingLimit = 1 WHERE FeedId = {feed}"), Is.Null);
        var empty = await Feed(database.Channels);
        Assert.That(await Sql.ErrorOf(database.Channels, $"DELETE FROM channels.Feed WHERE FeedId = {empty}"), Is.EqualTo(PermissionDenied));
        Assert.That(await Sql.Scalar(database.Channels, $"SELECT ServingLimit FROM channels.Feed WHERE FeedId = {feed}"), Is.EqualTo(1L));
    }

    [Test]
    public async Task The_payments_login_cannot_read_the_statement_entries()
    {
        var database = await TestRun.SharedDatabase();

        Assert.That(await Sql.ErrorOf(database.Payments, "SELECT * FROM channels.StatementEntry"), Is.EqualTo(PermissionDenied));
    }

    [Test]
    public async Task The_database_refuses_a_second_feed_for_one_account()
    {
        var database = await TestRun.SharedDatabase();
        var account = Account();
        await Feed(database.Channels, account);

        Assert.That(await Sql.ErrorOf(database.Channels, FeedInsert(account, "USD")), Is.EqualTo(UniqueKeyBroken));
    }

    [Test]
    public async Task The_database_refuses_entries_that_break_its_keys()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await Feed(database.Channels);
        var other = await Feed(database.Channels);
        var id = Hex();
        await Entry(database.Channels, feed, 1, id, source: "1");

        Assert.Multiple(async () =>
        {
            Assert.That(await Sql.ErrorOf(database.Channels, EntryInsert(feed, 1, Hex(), source: "2")), Is.EqualTo(UniqueKeyBroken), "the same feed and sequence number");
            Assert.That(await Sql.ErrorOf(database.Channels, EntryInsert(other, 1, id, source: "2")), Is.EqualTo(UniqueKeyBroken), "an entry id of another feed's entry");
            Assert.That(await Sql.ErrorOf(database.Channels, EntryInsert(feed, 2, Hex(), source: "1")), Is.EqualTo(UniqueKeyBroken), "the same source reference in a feed");
        });
    }

    [Test]
    public async Task The_database_refuses_entries_that_break_its_checks()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await Feed(database.Channels);
        var other = await Feed(database.Channels);
        var otherId = Hex();
        await Entry(database.Channels, other, 1, otherId);
        var ownId = Hex();

        Assert.Multiple(async () =>
        {
            Assert.That(await Sql.ErrorOf(database.Channels, EntryInsert(feed, 1, Hex(), amount: "0")), Is.EqualTo(ConstraintBroken), "an amount of zero");
            Assert.That(await Sql.ErrorOf(database.Channels, EntryInsert(feed, 1, Hex(), direction: "Credit")), Is.EqualTo(ConstraintBroken), "a direction with a capital");
            Assert.That(await Sql.ErrorOf(database.Channels, EntryInsert(feed, 1, Hex(), madeFrom: "undoing", returnOf: otherId)), Is.EqualTo(ConstraintBroken), "a return of another feed's entry");
            Assert.That(await Sql.ErrorOf(database.Channels, EntryInsert(feed, 1, ownId, returnOf: ownId)), Is.EqualTo(ConstraintBroken), "a return of the entry itself");
            Assert.That(await Sql.ErrorOf(database.Channels, EntryInsert(feed, 1, Hex(), madeFrom: "undoing")), Is.EqualTo(ConstraintBroken), "an undoing with no return of");
        });
    }

    [Test]
    public async Task The_database_refuses_a_feed_row_that_breaks_its_checks()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await Feed(database.Channels);

        Assert.Multiple(async () =>
        {
            Assert.That(await Sql.ErrorOf(database.Channels, $"UPDATE channels.Feed SET ServingLimit = 1 WHERE FeedId = {feed}"), Is.EqualTo(ConstraintBroken), "a serving limit above the last sequence number");
            Assert.That(await Sql.ErrorOf(database.Channels, $"UPDATE channels.Feed SET StopReason = N'balanceDiffers' WHERE FeedId = {feed}"), Is.EqualTo(ConstraintBroken), "a stop reason with no StoppedSince");
        });
    }

    internal static string Account() =>
        string.Create(CultureInfo.InvariantCulture, $"98-{RandomNumberGenerator.GetInt32(10000):D4}-{RandomNumberGenerator.GetInt32(10000000):D7}-{RandomNumberGenerator.GetInt32(1000):D3}");

    internal static string Hex() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    private static string FeedInsert(string account, string currency = "NZD") =>
        "INSERT INTO channels.Feed (AccountNumber, Currency, StartedAt, StartedBy, LastSequenceNumber, LastStatementBalance, ServingLimit) " +
        $"OUTPUT INSERTED.FeedId VALUES (N'{account}', '{currency}', '2026-12-22T00:00:00+00:00', N'local', 0, 0, 0)";

    private static async Task<int> Feed(string connectionString, string? account = null) =>
        (int)(await Sql.Scalar(connectionString, FeedInsert(account ?? Account())))!;

    private static string EntryInsert(int feed, long sequence, string id, string source = "1", string amount = "1", string direction = "credit", string madeFrom = "movement", string? returnOf = null) =>
        "INSERT INTO channels.StatementEntry (FeedId, SequenceNumber, EntryId, MadeFrom, Direction, Amount, Currency, StatementBalance, BookingDate, ValueDate, Kind, SourceBackend, SourceId, ReturnOf, AppendedAt) " +
        $"VALUES ({feed}, {sequence}, N'{id}', N'{madeFrom}', N'{direction}', {amount}, 'NZD', 1, '2026-12-05', '2026-12-05', N'ordinary', N'canned', N'{source}', {(returnOf is null ? "NULL" : $"N'{returnOf}'")}, '2026-12-22T00:00:00+00:00')";

    private static Task Entry(string connectionString, int feed, long sequence, string id, string source = "1") =>
        Sql.Execute(connectionString, EntryInsert(feed, sequence, id, source));

    private static Task Check(string connectionString, int feed) =>
        Sql.Execute(
            connectionString,
            "INSERT INTO channels.BackendBalanceCheck (FeedId, SequenceNumber, StatementBalance, BackendBalance, Currency, CheckedAt) " +
            $"VALUES ({feed}, 1, 1, 1, 'NZD', '2026-12-22T00:00:00+00:00')");
}
