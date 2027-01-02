using Microsoft.Data.SqlClient;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CO2 R2, R6 and R28: what the database keeps of a feed's backend and of the record of a carry-over, whatever the code does. Each test is connected as the
/// module login and writes its rows itself.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class CarryOverRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;

    private string _store = string.Empty;

    [SetUp]
    public async Task OpenTheStore() => _store = (await TestRun.SharedDatabase()).Channels;

    [Test]
    public async Task A_feed_has_no_backend_until_it_is_given_one_and_never_an_empty_one()
    {
        var (_, feed) = await StartedFeed(_store);
        Assert.That((await FeedById(_store, feed)).Backend, Is.Null);

        Assert.That(await ErrorOf($"UPDATE channels.Feed SET Backend = N'' WHERE FeedId = {feed}"), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf($"UPDATE channels.Feed SET Backend = N'canned' WHERE FeedId = {feed}"), Is.Null);
        Assert.That((await FeedById(_store, feed)).Backend, Is.EqualTo("canned"));
    }

    [Test]
    public async Task A_feed_goes_on_in_a_backend_once_and_leaves_a_backend_once()
    {
        var (_, feed) = await StartedFeed(_store);
        Assert.That(await ErrorOf(CarriedOver(feed, "first", "second")), Is.Null);

        Assert.That(await ErrorOf(CarriedOver(feed, "third", "second")), Is.EqualTo(KeyBroken), "a second record that goes on in the same backend");
        Assert.That(await ErrorOf(CarriedOver(feed, "first", "third")), Is.EqualTo(KeyBroken), "a second record that leaves the same backend");
        Assert.That(await ErrorOf(CarriedOver(feed, "second", "third")), Is.Null, "on into a third backend");
    }

    [Test]
    public async Task A_carry_over_is_between_two_backends_by_somebody_and_at_a_place_of_the_feed()
    {
        var (_, feed) = await StartedFeed(_store);

        Assert.Multiple(async () =>
        {
            Assert.That(await ErrorOf(CarriedOver(feed, "first", "first")), Is.EqualTo(ConstraintBroken), "the same backend twice");
            Assert.That(await ErrorOf(CarriedOver(feed, "", "second")), Is.EqualTo(ConstraintBroken), "no backend that it left");
            Assert.That(await ErrorOf(CarriedOver(feed, "first", "")), Is.EqualTo(ConstraintBroken), "no backend that it goes on in");
            Assert.That(await ErrorOf(CarriedOver(feed, "first", "second", by: "")), Is.EqualTo(ConstraintBroken), "nobody who asked");
            Assert.That(await ErrorOf(CarriedOver(feed, "first", "second", at: -1)), Is.EqualTo(ConstraintBroken), "a sequence number below zero");
            Assert.That(await ErrorOf(CarriedOver(int.MaxValue, "first", "second")), Is.EqualTo(ConstraintBroken), "no feed");
        });
    }

    [Test]
    public async Task The_record_of_a_carry_over_is_never_changed_or_removed()
    {
        var (_, feed) = await StartedFeed(_store);
        Assert.That(await ErrorOf(CarriedOver(feed, "first", "second")), Is.Null);

        Assert.That(await ErrorOf($"DELETE FROM channels.FeedCarryOver WHERE FeedId = {feed}"), Is.EqualTo(PermissionDenied));
        Assert.That(await ErrorOf($"UPDATE channels.FeedCarryOver SET PositionGiven = N'after:9' WHERE FeedId = {feed}"), Is.EqualTo(PermissionDenied));
    }

    private static string CarriedOver(int feed, string from, string to, long at = 3, string by = "ana") =>
        "INSERT INTO channels.FeedCarryOver "
        + "(FeedId, FromBackend, ToBackend, AtSequenceNumber, StatementBalance, Currency, PositionLeft, PositionGiven, BusinessDate, CarriedOverAt, CarriedOverBy) "
        + $"VALUES ({feed}, N'{from}', N'{to}', {at}, 600.00, 'NZD', N'after:3', N'after:1', '2026-12-06', '2027-01-03T09:30:00+00:00', N'{by}')";

    /// <summary>The number of the error that SQL Server gives for the statement, or null when it gives none.</summary>
    private async Task<int?> ErrorOf(string statement)
    {
        await using var connection = new SqlConnection(_store);
        await connection.OpenAsync();
        await using var command = new SqlCommand(statement, connection);
        try
        {
            await command.ExecuteNonQueryAsync();
            return null;
        }
        catch (SqlException error)
        {
            TestContext.Out.WriteLine($"{error.Number}: {error.Message}");
            return error.Number;
        }
    }
}
