using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH3 R7, R8 and R28: what the database keeps of a corporate customer and of an account given, whatever the code does.
/// Each test is connected as the module login and writes its rows itself.
/// </summary>
public class CorporateCustomerRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int PrimaryKeyBroken = 2627;

    [Test]
    public async Task The_module_login_makes_a_corporate_customer_and_never_changes_or_removes_one()
    {
        var database = await TestRun.SharedDatabase();
        var id = await Customer(database.Channels);

        Assert.That(await ErrorOf(database.Channels, $"UPDATE channels.CorporateCustomer SET MadeBy = N'ben' WHERE CorporateCustomerId = N'{id}'"), Is.EqualTo(PermissionDenied));
        Assert.That(await ErrorOf(database.Channels, $"DELETE FROM channels.CorporateCustomer WHERE CorporateCustomerId = N'{id}'"), Is.EqualTo(PermissionDenied));
        Assert.That(await Scalar(database.Channels, $"SELECT MadeBy FROM channels.CorporateCustomer WHERE CorporateCustomerId = N'{id}'"), Is.EqualTo("ana"));
    }

    [Test]
    public async Task The_module_login_gives_an_account_and_never_changes_or_takes_back_one()
    {
        var database = await TestRun.SharedDatabase();
        var id = await Customer(database.Channels);
        var other = await Customer(database.Channels);
        var (_, feedId) = await StartedFeed(database.Channels);
        Assert.That(await ErrorOf(database.Channels, Give(feedId, id)), Is.Null);

        Assert.That(await ErrorOf(database.Channels, $"UPDATE channels.CorporateCustomerAccount SET CorporateCustomerId = N'{other}' WHERE FeedId = {feedId}"), Is.EqualTo(PermissionDenied));
        Assert.That(await ErrorOf(database.Channels, $"DELETE FROM channels.CorporateCustomerAccount WHERE FeedId = {feedId}"), Is.EqualTo(PermissionDenied));
        Assert.That(await Scalar(database.Channels, $"SELECT CorporateCustomerId FROM channels.CorporateCustomerAccount WHERE FeedId = {feedId}"), Is.EqualTo(id));
    }

    [Test]
    public async Task The_database_gives_a_feed_to_one_corporate_customer_at_most()
    {
        var database = await TestRun.SharedDatabase();
        var id = await Customer(database.Channels);
        var other = await Customer(database.Channels);
        var (_, feedId) = await StartedFeed(database.Channels);
        Assert.That(await ErrorOf(database.Channels, Give(feedId, id)), Is.Null);

        Assert.That(await ErrorOf(database.Channels, Give(feedId, other)), Is.EqualTo(PrimaryKeyBroken));
    }

    [TestCase("Harbour")]
    [TestCase("harbour traders")]
    [TestCase("harbour_traders")]
    [TestCase("h\u0101rbour")]
    [TestCase("")]
    public async Task The_database_refuses_an_id_outside_its_form(string id)
    {
        var database = await TestRun.SharedDatabase();

        Assert.That(await ErrorOf(database.Channels, Make(id)), Is.EqualTo(ConstraintBroken));
    }

    private static async Task<string> Customer(string connectionString)
    {
        var id = "customer-" + RandomNumberGenerator.GetHexString(16, lowercase: true);
        Assert.That(await ErrorOf(connectionString, Make(id)), Is.Null);
        return id;
    }

    private static string Make(string id) =>
        $"INSERT INTO channels.CorporateCustomer (CorporateCustomerId, MadeAt, MadeBy) VALUES (N'{id}', '2026-12-22T09:30:00+00:00', N'ana')";

    private static string Give(int feedId, string id) =>
        $"INSERT INTO channels.CorporateCustomerAccount (FeedId, CorporateCustomerId, GivenAt, GivenBy) VALUES ({feedId}, N'{id}', '2026-12-22T09:30:00+00:00', N'ana')";

    /// <summary>The number of the error that SQL Server gives for the statement, or null when it gives none.</summary>
    private static async Task<int?> ErrorOf(string connectionString, string statement)
    {
        try
        {
            await Scalar(connectionString, statement);
            return null;
        }
        catch (SqlException error)
        {
            return error.Number;
        }
    }

    private static async Task<object?> Scalar(string connectionString, string statement)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(statement, connection);
        return await command.ExecuteScalarAsync();
    }
}
