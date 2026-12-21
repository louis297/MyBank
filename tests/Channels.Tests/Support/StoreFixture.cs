using System.Globalization;
using System.Security.Cryptography;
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

    public static ModuleContexts<ChannelsDbContext> Contexts(string connectionString) => ChannelsStore.Contexts(connectionString);

    public static async Task<FeedRecord?> Feed(string connectionString, string account)
    {
        await using var context = Contexts(connectionString).Create();
        return await context.Feeds.AsNoTracking().SingleOrDefaultAsync(feed => feed.AccountNumber == account);
    }

    public static async Task<IReadOnlyList<StatementEntryRecord>> Entries(string connectionString, int feedId)
    {
        await using var context = Contexts(connectionString).Create();
        return await context.StatementEntries.AsNoTracking().Where(entry => entry.FeedId == feedId).OrderBy(entry => entry.SequenceNumber).ToListAsync();
    }

    public static async Task<IReadOnlyList<BackendBalanceCheckRecord>> Checks(string connectionString, int feedId)
    {
        await using var context = Contexts(connectionString).Create();
        return await context.BackendBalanceChecks.AsNoTracking().Where(check => check.FeedId == feedId).OrderBy(check => check.CheckId).ToListAsync();
    }
}
