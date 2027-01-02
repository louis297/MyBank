using MyBank.Channels.Backend;
using MyBank.Channels.Tests.Support;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CO2 R18: the booking gate of a host that has a backend, each on a fresh database.</summary>
public sealed class FeedsGateTests
{
    private const string Another = "another";

    [Test]
    public async Task It_is_open_for_a_store_with_no_feed_for_feeds_with_no_backend_and_for_feeds_in_the_hosts()
    {
        await using var database = await TestRun.FreshDatabase();
        Assert.That(await IsOpen(database.Channels), Is.True, "no feed");

        var (_, feedId) = await StartedFeed(database.Channels);
        Assert.That(await IsOpen(database.Channels), Is.True, "a feed with no backend");

        await PutIn(database.Channels, feedId, CannedBackend.DefaultName);
        await StartedFeed(database.Channels);
        Assert.That(await IsOpen(database.Channels), Is.True, "a feed in the host's backend, and one with none");
    }

    [Test]
    public async Task It_is_closed_while_one_live_feed_is_in_another_backend()
    {
        await using var database = await TestRun.FreshDatabase();
        var (_, here) = await StartedFeed(database.Channels);
        await PutIn(database.Channels, here, CannedBackend.DefaultName);
        var (_, gone) = await StartedFeed(database.Channels);
        await PutIn(database.Channels, gone, Another);
        Assert.That(await IsOpen(database.Channels), Is.False);

        await PutIn(database.Channels, gone, CannedBackend.DefaultName);
        Assert.That(await IsOpen(database.Channels), Is.True, "the feed goes on in the host's backend");
    }

    [Test]
    public async Task It_is_open_with_a_withdrawn_feed_in_another_backend()
    {
        await using var database = await TestRun.FreshDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        await PutIn(database.Channels, feedId, Another);
        Assert.That(await IsOpen(database.Channels), Is.False);

        await Withdrawn(database.Channels, account);

        Assert.That(await IsOpen(database.Channels), Is.True);
    }

    private static Task<bool> IsOpen(string channels) => new FeedsGate(Contexts(channels), new HostBackend(CannedBackend.DefaultName)).IsOpen(CancellationToken.None);
}
