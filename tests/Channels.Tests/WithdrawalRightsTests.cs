using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH10 R24, R26, R28, R31, R33, R42 and R43: what the database keeps of a withdrawn feed, of the end of a giving and of the
/// backend's business dates, whatever the code does. Each test is connected as the module login and writes its rows itself.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class WithdrawalRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const int IndexBroken = 2601;
    private const string At = "'2026-12-23T09:30:00+00:00'";

    private string _store = string.Empty;

    [SetUp]
    public async Task OpenTheStore() => _store = (await TestRun.SharedDatabase()).Channels;

    [Test]
    public async Task The_feeds_of_an_account_are_a_chain_of_withdrawn_feeds_and_the_one_that_replaces_the_last()
    {
        var account = Account();
        var first = await Feed(account);
        Assert.That(await ErrorOf(FeedRow(account)), Is.EqualTo(KeyBroken), "a second feed that replaces none");
        Assert.That(await ErrorOf(FeedRow(account, first)), Is.EqualTo(ConstraintBroken), "a feed that replaces one that is not withdrawn");

        await Succeeds(FeedWithdrawal(first, account));

        Assert.That(await ErrorOf(FeedRow(Account(), first)), Is.EqualTo(ConstraintBroken), "a feed that replaces a withdrawn feed of another account");
        await Succeeds(FeedRow(account, first));
        Assert.That(await ErrorOf(FeedRow(account, first)), Is.EqualTo(KeyBroken), "a second feed that replaces the same one");
    }

    [Test]
    public async Task A_feed_is_withdrawn_once_under_its_own_account_number_and_one_request_id()
    {
        var (account, other) = (Account(), Account());
        var (feed, second) = (await Feed(account), await Feed(other));
        var request = Drawn();

        Assert.That(await ErrorOf(FeedWithdrawal(feed, other)), Is.EqualTo(ConstraintBroken), "under another account number than the feed's");
        await Succeeds(FeedWithdrawal(feed, account, request));
        Assert.That(await ErrorOf(FeedWithdrawal(feed, account)), Is.EqualTo(KeyBroken), "a second withdrawal of the feed");
        Assert.That(await ErrorOf(FeedWithdrawal(second, other, request)), Is.EqualTo(KeyBroken), "a second withdrawal under the request id");
    }

    [Test]
    public async Task The_givings_of_a_feed_are_a_chain_of_ended_givings_and_the_one_that_follows_the_last()
    {
        var customer = await MadeCustomer(_store);
        var (feed, other) = (await Feed(Account()), await Feed(Account()));
        var first = await Giving(feed, customer);
        Assert.That(await ErrorOf(GivingRow(feed, customer)), Is.EqualTo(KeyBroken), "a second giving that follows none");
        Assert.That(await ErrorOf(GivingRow(feed, customer, first)), Is.EqualTo(ConstraintBroken), "a giving that follows one that has not ended");

        await Succeeds(End(first, feed));

        Assert.That(await ErrorOf(GivingRow(other, customer, first)), Is.EqualTo(ConstraintBroken), "a giving that follows one of another feed");
        await Succeeds(GivingRow(feed, customer, first));
        Assert.That(await ErrorOf(GivingRow(feed, customer, first)), Is.EqualTo(KeyBroken), "a second giving that follows the same one");
    }

    [Test]
    public async Task A_giving_ends_once_under_its_own_feed_and_one_request_id()
    {
        var customer = await MadeCustomer(_store);
        var (feed, other) = (await Feed(Account()), await Feed(Account()));
        var (giving, second) = (await Giving(feed, customer), await Giving(other, customer));
        var request = Drawn();

        Assert.That(await ErrorOf(End(giving, other)), Is.EqualTo(ConstraintBroken), "under another feed than the giving's");
        await Succeeds(End(giving, feed, request));
        Assert.That(await ErrorOf(End(giving, feed)), Is.EqualTo(KeyBroken), "a second end of the giving");
        Assert.That(await ErrorOf(End(second, other, request)), Is.EqualTo(KeyBroken), "a second end under the request id");
    }

    [Test]
    public async Task A_withdrawal_the_end_of_a_giving_and_an_accepted_business_date_are_never_changed_or_removed()
    {
        var account = Account();
        var feed = await Feed(account);
        await Succeeds(FeedWithdrawal(feed, account));
        var given = await Feed(Account());
        var giving = await Giving(given, await MadeCustomer(_store));
        await Succeeds(End(giving, given));
        var date = Date();
        await Succeeds(Accepted(date));

        foreach (var (table, column, key) in new[]
                 {
                     ("FeedWithdrawal", "Reason", $"FeedId = {feed}"), ("AccountWithdrawal", "Reason", $"GivingId = {giving}"),
                     ("AcceptedBusinessDate", "ConfirmedBy", $"BusinessDate = '{date}'"),
                 })
        {
            Assert.That(await ErrorOf($"UPDATE channels.{table} SET {column} = N'x' WHERE {key}"), Is.EqualTo(PermissionDenied), $"update {table}");
            Assert.That(await ErrorOf($"DELETE FROM channels.{table} WHERE {key}"), Is.EqualTo(PermissionDenied), $"delete {table}");
        }
    }

    [Test]
    public async Task A_jump_ends_and_is_never_removed_and_one_at_most_is_open()
    {
        await using var fresh = await TestRun.FreshDatabase();
        _store = fresh.Channels;
        await Succeeds(Jump("2026-12-08", "2027-01-01"));

        Assert.That(await ErrorOf(Jump("2026-12-08", "2027-02-01")), Is.EqualTo(IndexBroken), "a second jump that has not ended");
        await Succeeds($"UPDATE channels.BusinessDateJump SET EndedAt = {At} WHERE EndedAt IS NULL");
        await Succeeds(Jump("2026-12-08", "2027-02-01"));
        await Succeeds($"UPDATE channels.BusinessDateJump SET EndedAt = {At} WHERE EndedAt IS NULL");
        Assert.That(await ErrorOf("DELETE FROM channels.BusinessDateJump"), Is.EqualTo(PermissionDenied));
    }

    [TestCase("2026-12-08")]
    [TestCase("2026-12-07")]
    public async Task A_jump_is_to_a_later_date(string to) => Assert.That(await ErrorOf(Jump("2026-12-08", to)), Is.EqualTo(ConstraintBroken));

    [Test]
    public async Task A_business_date_is_accepted_once()
    {
        var date = Date();
        await Succeeds(Accepted(date));

        Assert.That(await ErrorOf(Accepted(date)), Is.EqualTo(KeyBroken));
    }

    [Test]
    public async Task A_feed_a_giving_an_entry_a_check_and_a_statement_day_are_taken_as_before()
    {
        var feed = await Feed(Account());
        await Giving(feed, await MadeCustomer(_store));
        await Succeeds(
            "INSERT INTO channels.StatementEntry (FeedId, SequenceNumber, EntryId, MadeFrom, Direction, Amount, Currency, StatementBalance, BookingDate, ValueDate, Kind, SourceBackend, SourceId, AppendedAt) "
            + $"VALUES ({feed}, 1, N'{Drawn()}', N'movement', N'credit', 600.00, 'NZD', 600.00, '2026-12-06', '2026-12-06', N'ordinary', N'canned', N'S1', {At})");
        await Succeeds(
            "INSERT INTO channels.BackendBalanceCheck (FeedId, SequenceNumber, StatementBalance, BackendBalance, Currency, CheckedAt, BusinessDate) "
            + $"VALUES ({feed}, 1, 600.00, 600.00, 'NZD', {At}, '2026-12-07')");
        await Succeeds(
            "INSERT INTO channels.StatementDay (FeedId, StatementDate, StatementId, AfterSequenceNumber, LastSequenceNumber, OpeningBalance, ClosingBalance, Currency, EndedAt) "
            + $"VALUES ({feed}, '2026-12-06', N'{Drawn()}', 0, 1, 0.00, 600.00, 'NZD', {At})");
    }

    private static string Drawn() => RandomNumberGenerator.GetHexString(32, lowercase: true);

    /// <summary>A date that no other test of the shared database accepts.</summary>
    private static string Date() => new DateOnly(2100, 1, 1).AddDays(RandomNumberGenerator.GetInt32(300_000)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task Succeeds(string statement) => Assert.That(await ErrorOf(statement), Is.Null, statement);

    private async Task<int> Feed(string account) => (int)(await Scalar(FeedRow(account)))!;

    private async Task<int> Giving(int feed, string customer) => (int)(await Scalar(GivingRow(feed, customer)))!;

    private static string Number(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "NULL";

    private static string FeedRow(string account, int? replaces = null) =>
        "INSERT INTO channels.Feed (AccountNumber, Currency, StartedAt, StartedBy, LastSequenceNumber, LastStatementBalance, ServingLimit, Replaces) "
        + $"OUTPUT INSERTED.FeedId VALUES (N'{account}', 'NZD', {At}, N'ana', 0, 0, 0, {Number(replaces)})";

    private static string FeedWithdrawal(int feed, string account, string? request = null) =>
        "INSERT INTO channels.FeedWithdrawal (FeedId, AccountNumber, RequestId, Reason, WithdrawnAt, WithdrawnBy) "
        + $"VALUES ({feed}, N'{account}', N'{request ?? Drawn()}', N'Started in NZD, the account is in USD', {At}, N'ana')";

    private static string GivingRow(int feed, string customer, int? follows = null) =>
        "INSERT INTO channels.CorporateCustomerAccount (FeedId, CorporateCustomerId, GivenAt, GivenBy, Follows) "
        + $"OUTPUT INSERTED.GivingId VALUES ({feed}, N'{customer}', {At}, N'ana', {Number(follows)})";

    private static string End(int giving, int feed, string? request = null) =>
        "INSERT INTO channels.AccountWithdrawal (GivingId, FeedId, RequestId, Reason, WithdrawnAt, WithdrawnBy) "
        + $"VALUES ({giving}, {feed}, N'{request ?? Drawn()}', N'Given to the wrong corporate customer', {At}, N'ana')";

    private static string Accepted(string date) => $"INSERT INTO channels.AcceptedBusinessDate (BusinessDate, AcceptedAt) VALUES ('{date}', {At})";

    private static string Jump(string from, string to) => $"INSERT INTO channels.BusinessDateJump (FromDate, ToDate, SeenAt) VALUES ('{from}', '{to}', {At})";

    /// <summary>
    /// The number of the error that SQL Server gives for the statement, or null when it gives none. What it says goes to the output
    /// of the test: a number alone does not name the constraint.
    /// </summary>
    private async Task<int?> ErrorOf(string statement)
    {
        try
        {
            await Scalar(statement);
            return null;
        }
        catch (SqlException error)
        {
            TestContext.Out.WriteLine($"{error.Number}: {error.Message}");
            return error.Number;
        }
    }

    private async Task<object?> Scalar(string statement)
    {
        await using var connection = new SqlConnection(_store);
        await connection.OpenAsync();
        await using var command = new SqlCommand(statement, connection);
        return await command.ExecuteScalarAsync();
    }
}
