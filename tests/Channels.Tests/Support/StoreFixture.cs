using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Tests.Support;

/// <summary>What the tests of the channel store share: account numbers of their own, and reads of the store.</summary>
internal static class StoreFixture
{
    public static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 30, 0, TimeSpan.Zero);

    /// <summary>An account number that no other test uses (ADR 0002 point 28).</summary>
    public static string Account() =>
        string.Create(CultureInfo.InvariantCulture, $"96-{RandomNumberGenerator.GetInt32(10000):D4}-{RandomNumberGenerator.GetInt32(10000000):D7}-{RandomNumberGenerator.GetInt32(1000):D3}");

    /// <summary>A corporate customer id that no other test uses.</summary>
    public static string CustomerId() => "c-" + RandomNumberGenerator.GetHexString(16, lowercase: true);

    public static ModuleContexts<ChannelsDbContext> Contexts(string connectionString) => ChannelsStore.Contexts(connectionString);

    public static async Task<FeedRecord?> Feed(string connectionString, string account)
    {
        await using var context = Contexts(connectionString).Create();
        return await context.Feeds.AsNoTracking().SingleOrDefaultAsync(feed => feed.AccountNumber == account);
    }

    /// <summary>Every feed of an account, live and withdrawn, in the order in which they were started.</summary>
    public static async Task<IReadOnlyList<FeedRecord>> FeedsOf(string connectionString, string account)
    {
        await using var context = Contexts(connectionString).Create();
        return await context.Feeds.AsNoTracking().Where(feed => feed.AccountNumber == account).OrderBy(feed => feed.FeedId).ToListAsync();
    }

    /// <summary>Every column of a feed's row, as text: for a test that says that the row is as it was.</summary>
    public static string All(FeedRecord feed) =>
        string.Join(' ', typeof(FeedRecord).GetProperties().Select(column => $"{column.Name}={column.GetValue(feed)}"));

    /// <summary>Every row of every table of the module schema, as text: for a test that says that nothing was written.</summary>
    public static async Task<IReadOnlyList<string>> EveryRow(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        var tables = new List<string>();
        await using (var list = new SqlCommand("SELECT name FROM sys.tables WHERE schema_id = SCHEMA_ID(N'channels') ORDER BY name;", connection))
        await using (var names = await list.ExecuteReaderAsync())
        {
            while (await names.ReadAsync())
            {
                tables.Add(names.GetString(0));
            }
        }

        Assert.That(tables, Has.Count.GreaterThanOrEqualTo(11));
        var rows = new List<string>();
        foreach (var table in tables)
        {
            await using var read = new SqlCommand($"SELECT (SELECT * FROM channels.[{table}] FOR JSON PATH, INCLUDE_NULL_VALUES);", connection);
            rows.Add($"{table}: {await read.ExecuteScalarAsync()}");
        }

        return rows;
    }

    /// <summary>Withdraws the live feed of an account, under a request id of its own.</summary>
    public static async Task Withdrawn(string connectionString, string account) => Assert.That(
        await new Feeds.FeedWithdrawing(Contexts(connectionString), new Microsoft.Extensions.Time.Testing.FakeTimeProvider(Now), new ListLogger<Feeds.FeedWithdrawing>())
            .Withdraw(Guid.NewGuid().ToString("N"), account, "Started wrongly", "test", CancellationToken.None),
        Is.EqualTo(Feeds.WithdrawFeedOutcome.Withdrawn));

    /// <summary>Starts a feed for an account that has no live one, and gives back its id.</summary>
    public static async Task<int> StartedAgain(string connectionString, string account, string currency = "NZD")
    {
        await new Feeds.FeedStarting(Contexts(connectionString), new Microsoft.Extensions.Time.Testing.FakeTimeProvider(Now)).Start(account, currency, "test", CancellationToken.None);
        return (await FeedsOf(connectionString, account))[^1].FeedId;
    }

    public static async Task<FeedRecord> FeedById(string connectionString, int feedId)
    {
        await using var context = Contexts(connectionString).Create();
        return await context.Feeds.AsNoTracking().SingleAsync(feed => feed.FeedId == feedId);
    }

    /// <summary>Puts a feed in a backend, as a carry-over would, and changes nothing else of it (CO2 R2).</summary>
    public static async Task PutIn(string connectionString, int feedId, string backend)
    {
        await using var context = Contexts(connectionString).Create();
        Assert.That(
            await context.Feeds.Where(feed => feed.FeedId == feedId).ExecuteUpdateAsync(set => set.SetProperty(feed => feed.Backend, backend)),
            Is.EqualTo(1));
    }

    public static async Task<CorporateCustomerRecord?> Customer(string connectionString, string id)
    {
        await using var context = Contexts(connectionString).Create();
        return await context.CorporateCustomers.AsNoTracking().SingleOrDefaultAsync(customer => customer.CorporateCustomerId == id);
    }

    /// <summary>Makes a corporate customer of the test's own, and gives back its id.</summary>
    public static async Task<string> MadeCustomer(string connectionString)
    {
        var id = CustomerId();
        await new Customers.CorporateCustomerMaking(Contexts(connectionString), new Microsoft.Extensions.Time.Testing.FakeTimeProvider(Now))
            .Make(id, "test", CancellationToken.None);
        return id;
    }

    /// <summary>To whom a feed is given, or null when it is given to nobody.</summary>
    public static async Task<CorporateCustomerAccountRecord?> Given(string connectionString, int feedId)
    {
        await using var context = Contexts(connectionString).Create();
        return await context.CorporateCustomerAccounts.AsNoTracking().SingleOrDefaultAsync(given => given.FeedId == feedId);
    }

    /// <summary>Starts a feed for a new account, and gives back its account number and its id.</summary>
    public static async Task<(string Account, int FeedId)> StartedFeed(string connectionString, string currency = "NZD")
    {
        var account = Account();
        await new Feeds.FeedStarting(Contexts(connectionString), new Microsoft.Extensions.Time.Testing.FakeTimeProvider(Now))
            .Start(account, currency, "test", CancellationToken.None);
        return (account, (await Feed(connectionString, account))!.FeedId);
    }

    public static async Task<IReadOnlyList<StatementEntryRecord>> Entries(string connectionString, int feedId)
    {
        await using var context = Contexts(connectionString).Create();
        return await context.StatementEntries.AsNoTracking().Where(entry => entry.FeedId == feedId).OrderBy(entry => entry.SequenceNumber).ToListAsync();
    }

    public static async Task<IReadOnlyList<StatementDayRecord>> StatementDays(string connectionString, int feedId)
    {
        await using var context = Contexts(connectionString).Create();
        return await context.StatementDays.AsNoTracking().Where(day => day.FeedId == feedId).OrderBy(day => day.StatementDate).ToListAsync();
    }

    /// <summary>The accepted business dates, in their order: each with the hour and minute it was taken at, and who confirmed it.</summary>
    public static async Task<IReadOnlyList<string>> AcceptedDates(string connectionString)
    {
        await using var context = Contexts(connectionString).Create();
        return (await context.AcceptedBusinessDates.AsNoTracking().OrderBy(row => row.BusinessDate).ToListAsync())
            .ConvertAll(row => string.Create(CultureInfo.InvariantCulture, $"{row.BusinessDate} {row.AcceptedAt:HH:mm}{(row.ConfirmedBy is null ? "" : $" by {row.ConfirmedBy}")}"));
    }

    /// <summary>The jumps of the business date, in the order in which they were met.</summary>
    public static async Task<IReadOnlyList<string>> BusinessDateJumps(string connectionString)
    {
        await using var context = Contexts(connectionString).Create();
        return (await context.BusinessDateJumps.AsNoTracking().OrderBy(row => row.JumpId).ToListAsync())
            .ConvertAll(row => string.Create(
                CultureInfo.InvariantCulture, $"{row.FromDate} to {row.ToDate}, seen {row.SeenAt:HH:mm}, {(row.EndedAt is { } ended ? $"ended {ended:HH:mm}" : "open")}"));
    }

    public static async Task<IReadOnlyList<BackendBalanceCheckRecord>> Checks(string connectionString, int feedId)
    {
        await using var context = Contexts(connectionString).Create();
        return await context.BackendBalanceChecks.AsNoTracking().Where(check => check.FeedId == feedId).OrderBy(check => check.CheckId).ToListAsync();
    }
}
