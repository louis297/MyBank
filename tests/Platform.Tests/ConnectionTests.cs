using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MyBank.Platform.Tests.Support;
using MyBank.Testing;

namespace MyBank.Platform.Tests;

/// <summary>CH2 R6 and R8: the lock time-out of every connection, and what the driver does with too many decimal places.</summary>
public class ConnectionTests
{
    [Test]
    public async Task A_connection_Platform_opened_has_a_lock_time_out_of_5_seconds_also_from_the_pool()
    {
        var database = await TestRun.SharedDatabase();

        Assert.That(await LockTimeout(database.Channels, null), Is.EqualTo(5000));
        Assert.That(await LockTimeout(database.Channels, null), Is.EqualTo(5000));
    }

    [Test]
    public async Task A_test_may_give_another_lock_time_out()
    {
        var database = await TestRun.SharedDatabase();

        Assert.That(await LockTimeout(database.Channels, TimeSpan.FromMilliseconds(200)), Is.EqualTo(200));
    }

    [Test]
    public async Task The_context_retries_nothing_of_its_own()
    {
        var database = await TestRun.SharedDatabase();
        await using var context = Store.Context(database.Channels);

        Assert.That(context.Database.CreateExecutionStrategy().RetriesOnFailure, Is.False);
    }

    [TestCase("1.00005", "1.0001", true)]
    [TestCase("-1.00005", "-1.0001", true)]
    [TestCase("1.00004", "1.0000", true)]
    [TestCase("1.00005", "1.0001", false)]
    [TestCase("-1.00005", "-1.0001", false)]
    [TestCase("1.00004", "1.0000", false)]
    public async Task The_driver_rounds_a_fifth_decimal_place_half_away_from_zero_with_no_error(string sent, string stored, bool declared)
    {
        var database = await TestRun.SharedDatabase();
        var feed = await Store.RawFeed(database.Channels, Store.Account());
        var value = decimal.Parse(sent, System.Globalization.CultureInfo.InvariantCulture);
        var parameter = declared
            ? new SqlParameter("@value", SqlDbType.Decimal) { Precision = 19, Scale = 4, Value = value }
            : new SqlParameter("@value", value);

        await Store.Execute(database.Channels, "UPDATE channels.Feed SET LastStatementBalance = @value WHERE FeedId = @feed", parameter, new SqlParameter("@feed", feed));

        var read = (decimal)(await Store.Scalar(database.Channels, "SELECT LastStatementBalance FROM channels.Feed WHERE FeedId = @feed", new SqlParameter("@feed", feed)))!;
        Assert.That(read.ToString(System.Globalization.CultureInfo.InvariantCulture), Is.EqualTo(stored));
    }

    private static async Task<int> LockTimeout(string connectionString, TimeSpan? lockTimeout)
    {
        await using var context = Store.Context(connectionString, lockTimeout);
        return (await context.Database.SqlQueryRaw<int>("SELECT @@LOCK_TIMEOUT AS Value").ToListAsync()).Single();
    }
}
