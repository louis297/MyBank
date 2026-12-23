using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MyBank.Channels.Store;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH8 R9, R10, R13, R20 and R21: what the database keeps of a statement day, whatever the code does. Each test writes
/// its rows as the module login, for a feed of its own.
/// </summary>
public class StatementDayRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int UniqueConstraintBroken = 2627;

    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly BusinessDate Sixth = BusinessDate.Of(2026, 12, 6);

    [Test]
    public async Task A_statement_day_is_read_back_as_it_was_written()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var written = Day((await StartedFeed(store)).FeedId, Sixth);

        Assert.That(await ErrorOf(store, written), Is.Null);

        var read = await Read(store, written.FeedId);
        Assert.That(
            (read.StatementDate, read.StatementId, read.AfterSequenceNumber, read.LastSequenceNumber, read.OpeningBalance, read.ClosingBalance, read.Currency, read.EndedAt),
            Is.EqualTo((Sixth, written.StatementId, 1L, 3L, Money.Of(100m, Nzd), Money.Of(-20.05m, Nzd), Nzd, Now)));
    }

    [Test]
    public async Task The_module_login_never_updates_or_deletes_a_statement_day()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var written = Day((await StartedFeed(store)).FeedId, Sixth);
        Assert.That(await ErrorOf(store, written), Is.Null);

        Assert.That(await ErrorOf(store, $"UPDATE channels.StatementDay SET ClosingBalance = 1 WHERE FeedId = {written.FeedId}"), Is.EqualTo(PermissionDenied));
        Assert.That(await ErrorOf(store, $"DELETE FROM channels.StatementDay WHERE FeedId = {written.FeedId}"), Is.EqualTo(PermissionDenied));

        Assert.That((await Read(store, written.FeedId)).ClosingBalance, Is.EqualTo(written.ClosingBalance));
    }

    [Test]
    public async Task A_feed_has_one_statement_day_for_a_date_and_another_feed_has_its_own()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var feedId = (await StartedFeed(store)).FeedId;
        Assert.That(await ErrorOf(store, Day(feedId, Sixth)), Is.Null);

        Assert.That(await ErrorOf(store, Day(feedId, Sixth)), Is.EqualTo(UniqueConstraintBroken));
        Assert.That(await ErrorOf(store, Day((await StartedFeed(store)).FeedId, Sixth)), Is.Null);
    }

    [Test]
    public async Task One_statement_id_is_of_one_statement_day_over_all_feeds()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var first = Day((await StartedFeed(store)).FeedId, Sixth);
        Assert.That(await ErrorOf(store, first), Is.Null);
        var second = Day((await StartedFeed(store)).FeedId, Sixth.AddDays(1));
        second.StatementId = first.StatementId;

        Assert.That(await ErrorOf(store, second), Is.EqualTo(UniqueConstraintBroken));
    }

    [TestCase(3, 2)]
    [TestCase(-1, 2)]
    public async Task A_day_whose_sequence_numbers_are_no_range_is_refused(long after, long last)
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var day = Day((await StartedFeed(store)).FeedId, Sixth);
        (day.AfterSequenceNumber, day.LastSequenceNumber) = (after, last);

        Assert.That(await ErrorOf(store, day), Is.EqualTo(ConstraintBroken));
    }

    [Test]
    public async Task A_check_has_a_business_date_or_none_and_a_feed_a_next_statement_date_or_none()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var feedId = (await StartedFeed(store)).FeedId;
        Assert.That((await FeedById(store, feedId)).NextStatementDate, Is.Null);

        await using (var context = Contexts(store).Create())
        {
            context.BackendBalanceChecks.Add(Check(feedId, Sixth));
            await context.SaveChangesAsync();
            context.BackendBalanceChecks.Add(Check(feedId, businessDate: null));
            (await context.Feeds.SingleAsync(feed => feed.FeedId == feedId)).NextStatementDate = Sixth;
            await context.SaveChangesAsync();
        }

        Assert.That((await Checks(store, feedId)).Select(check => check.BusinessDate), Is.EqualTo(new BusinessDate?[] { Sixth, null }));
        Assert.That((await FeedById(store, feedId)).NextStatementDate, Is.EqualTo(Sixth));
    }

    private static StatementDayRecord Day(int feedId, BusinessDate date) => new()
    {
        FeedId = feedId,
        StatementDate = date,
        StatementId = RandomNumberGenerator.GetHexString(32, lowercase: true),
        AfterSequenceNumber = 1,
        LastSequenceNumber = 3,
        Currency = Nzd,
        OpeningBalance = Money.Of(100m, Nzd),
        ClosingBalance = Money.Of(-20.05m, Nzd),
        EndedAt = Now,
    };

    private static BackendBalanceCheckRecord Check(int feedId, BusinessDate? businessDate) => new()
    {
        FeedId = feedId,
        Currency = Nzd,
        StatementBalance = Money.Zero(Nzd),
        BackendBalance = Money.Zero(Nzd),
        CheckedAt = Now,
        BusinessDate = businessDate,
    };

    private static async Task<StatementDayRecord> Read(string connectionString, int feedId)
    {
        await using var context = Contexts(connectionString).Create();
        return await context.StatementDays.AsNoTracking().SingleAsync(row => row.FeedId == feedId);
    }

    /// <summary>The number of the error that SQL Server gives when the row is inserted, or null when it takes it.</summary>
    private static async Task<int?> ErrorOf(string connectionString, StatementDayRecord day)
    {
        await using var context = Contexts(connectionString).Create();
        context.StatementDays.Add(day);
        try
        {
            await context.SaveChangesAsync();
            return null;
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException refused)
        {
            return refused.Number;
        }
    }

    /// <summary>The number of the error that SQL Server gives for the statement, or null when it gives none.</summary>
    private static async Task<int?> ErrorOf(string connectionString, string statement)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(statement, connection);
        try
        {
            await command.ExecuteNonQueryAsync();
            return null;
        }
        catch (SqlException error)
        {
            return error.Number;
        }
    }
}
