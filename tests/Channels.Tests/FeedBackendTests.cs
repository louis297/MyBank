using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Intake;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CO2 R2 to R5: the backend that a feed is in, which a run of intake gives it, and what intake does with a feed that is in another one.</summary>
public sealed class FeedBackendTests
{
    private const string Another = "another";

    private static readonly BusinessDate Eighth = BusinessDate.Of(2026, 12, 8);

    private static IEnumerable<TestCaseData> FirstRuns()
    {
        yield return new TestCaseData((CannedAccount account) => account.Credit("1", 1m), RunEnd.Done).SetName("A run that takes a page in gives a feed its backend");
        yield return new TestCaseData((CannedAccount account) => account, RunEnd.Done).SetName("A run whose last page is empty gives a feed its backend");
        yield return new TestCaseData((CannedAccount account) => account.Credit("1", 1m).Credit("1", 2m), RunEnd.Stopped).SetName("A run that stops a feed at an item gives it its backend");
        yield return new TestCaseData(
            (CannedAccount account) =>
            {
                account.Unknown = true;
                return account;
            },
            RunEnd.Stopped).SetName("A run that stops a feed for an unknown account gives it its backend");
    }

    [TestCaseSource(nameof(FirstRuns))]
    public async Task A_run_gives_a_feed_its_backend(Func<CannedAccount, CannedAccount> activity, RunEnd end)
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var (account, feedId) = await StartedFeed(store);
        Assert.That((await FeedById(store, feedId)).Backend, Is.Null);
        var backend = new CannedBackend();
        activity(backend.Account(account));

        Assert.That(await IntakeRunTests.Run(store, backend, feedId), Is.EqualTo(end));

        Assert.That((await FeedById(store, feedId)).Backend, Is.EqualTo(CannedBackend.DefaultName));
    }

    [Test]
    public async Task A_run_that_gets_no_answer_gives_a_feed_no_backend()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var (account, feedId) = await StartedFeed(store);
        var backend = new CannedBackend();
        backend.Account(account).Unreachable = "away";

        Assert.That(await IntakeRunTests.Run(store, backend, feedId), Is.EqualTo(RunEnd.Unreachable));

        Assert.That((await FeedById(store, feedId)).Backend, Is.Null);
    }

    [Test]
    public async Task A_run_for_a_feed_in_another_backend_asks_the_port_for_nothing_and_writes_nothing()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var (account, feedId) = await StartedFeed(store);
        await PutIn(store, feedId, Another);
        var before = All(await FeedById(store, feedId));
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m);

        Assert.That(await IntakeRunTests.Run(store, backend, feedId), Is.EqualTo(RunEnd.InAnotherBackend));

        Assert.That(canned.Calls, Is.Zero);
        Assert.That(All(await FeedById(store, feedId)), Is.EqualTo(before));
        Assert.That(await Entries(store, feedId), Is.Empty);
        Assert.That(await Checks(store, feedId), Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task A_feed_that_goes_on_in_another_backend_while_a_run_holds_an_answer_is_left_as_it_is(bool unknownAccount)
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var (account, feedId) = await StartedFeed(store);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m);
        canned.Unknown = unknownAccount;
        canned.Before = _ => PutIn(store, feedId, Another);

        Assert.That(await IntakeRunTests.Run(store, backend, feedId), Is.EqualTo(RunEnd.InAnotherBackend));

        var feed = await FeedById(store, feedId);
        Assert.That((feed.Backend, feed.IntakePosition, feed.StopReason, feed.LastSequenceNumber), Is.EqualTo((Another, (string?)null, (string?)null, 0L)));
        Assert.That(await Entries(store, feedId), Is.Empty);
        Assert.That(await Checks(store, feedId), Is.Empty);
    }

    [Test]
    public async Task A_tick_asks_for_a_run_for_a_feed_with_no_backend_and_for_one_in_the_hosts_and_for_none_for_one_in_another()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = new CannedBackend { BusinessDate = Eighth };
        var (with, withId) = await StartedFeed(database.Channels);
        var (gone, goneId) = await StartedFeed(database.Channels);
        backend.Account(with).Credit("1", 1m);
        backend.Account(gone).Credit("1", 1m);
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:00:05");
        await host.WaitForTicks(1);
        using var meters = new FeedMeters(host.Services.GetRequiredService<IMeterFactory>());
        Assert.That(meters.Gauge(FeedAlerts.StoppedGauge).Select(one => one.Item1), Is.EquivalentTo(new[] { with, gone }));

        await PutIn(database.Channels, goneId, Another);
        var (without, withoutId) = await StartedFeed(database.Channels);
        backend.Account(without).Credit("1", 1m);
        var (callsWith, callsGone) = (backend.Account(with).Calls, backend.Account(gone).Calls);
        host.Time.Advance(TimeSpan.FromSeconds(5));
        await host.WaitForTicks(2);

        Assert.That((backend.Account(with).Calls, backend.Account(gone).Calls, backend.Account(without).Calls), Is.EqualTo((callsWith + 1, callsGone, 1)));
        Assert.That((await FeedById(database.Channels, withId)).Backend, Is.EqualTo(CannedBackend.DefaultName));
        Assert.That((await FeedById(database.Channels, withoutId)).Backend, Is.EqualTo(CannedBackend.DefaultName));
        Assert.That(meters.Gauge(FeedAlerts.StoppedGauge).Select(one => one.Item1), Is.EquivalentTo(new[] { with, without }));
        Assert.That(meters.Gauge(FeedAlerts.LastAgreedCheckAgeGauge).Select(one => one.Item1), Is.EquivalentTo(new[] { with, without }));
    }

    [TestCase(8, TestName = "While a feed is in another backend no business date is taken that the bank would take as right")]
    [TestCase(28, TestName = "While a feed is in another backend no business date is taken that the bank would be held at")]
    public async Task A_tick_that_finds_a_feed_in_another_backend_takes_no_business_date(int december)
    {
        await using var database = await TestRun.FreshDatabase();
        var (_, goneId) = await StartedFeed(database.Channels);
        var (account, feedId) = await StartedFeed(database.Channels);
        await new BusinessDates(database.Channels).Accept(BusinessDate.Of(2026, 12, 7));
        await PutIn(database.Channels, goneId, Another);
        var backend = new CannedBackend { BusinessDate = BusinessDate.Of(2026, 12, december) };
        backend.Account(account).Credit("1", 1m);

        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:00:05");
        await host.WaitForTicks(1);

        Assert.That(backend.BusinessDateCalls, Is.Zero);
        Assert.That(await AcceptedDates(database.Channels), Has.Count.EqualTo(1));
        Assert.That(await BusinessDateJumps(database.Channels), Is.Empty);
        Assert.That((await Checks(database.Channels, feedId)).Select(check => check.BusinessDate), Is.EqualTo(new BusinessDate?[] { null }));
        Assert.That((await FeedById(database.Channels, feedId)).NextStatementDate, Is.Null);
    }

    [Test]
    public async Task The_first_tick_that_finds_no_feed_in_another_backend_takes_the_date_as_before()
    {
        await using var database = await TestRun.FreshDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        await PutIn(database.Channels, feedId, Another);
        var backend = new CannedBackend { BusinessDate = Eighth };
        backend.Account(account).Credit("1", 1m);
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:00:05");
        await host.WaitForTicks(1);
        Assert.That(await AcceptedDates(database.Channels), Is.Empty);

        await PutIn(database.Channels, feedId, CannedBackend.DefaultName);
        host.Time.Advance(TimeSpan.FromSeconds(5));
        await host.WaitForTicks(2);

        Assert.That(await AcceptedDates(database.Channels), Has.Count.EqualTo(1).And.All.StartsWith("2026-12-08"));
        Assert.That((await Checks(database.Channels, feedId)).Select(check => check.BusinessDate), Is.EqualTo(new BusinessDate?[] { Eighth }));
    }

    /// <summary>CO2 R23.</summary>
    [Test]
    public async Task A_worker_tells_of_the_feeds_in_another_backend_when_it_first_finds_them_when_their_number_changes_and_when_it_finds_none_again()
    {
        await using var database = await TestRun.FreshDatabase();
        var (_, first) = await StartedFeed(database.Channels);
        var (_, second) = await StartedFeed(database.Channels);
        await PutIn(database.Channels, first, Another);
        await PutIn(database.Channels, second, Another);
        await using var host = await WorkerHost.Start(database.Channels, new CannedBackend { BusinessDate = Eighth }, interval: "00:00:05");
        await host.WaitForTicks(1);
        await Tick(2);
        Assert.That(Told(), Is.EqualTo(new[] { (LogLevel.Warning, "2") }));

        await PutIn(database.Channels, second, CannedBackend.DefaultName);
        await Tick(3);
        await Tick(4);
        Assert.That(Told(), Is.EqualTo(new[] { (LogLevel.Warning, "2"), (LogLevel.Warning, "1") }));

        await PutIn(database.Channels, first, CannedBackend.DefaultName);
        await Tick(5);
        await Tick(6);
        Assert.That(Told(), Is.EqualTo(new[] { (LogLevel.Warning, "2"), (LogLevel.Warning, "1"), (LogLevel.Information, "none") }));

        async Task Tick(int number)
        {
            host.Time.Advance(TimeSpan.FromSeconds(5));
            await host.WaitForTicks(number);
        }

        // Each entry with its number, and with the names of both backends.
        IReadOnlyList<(LogLevel, string)> Told() =>
        [
            .. host.Logs.Entries
                .Where(entry => entry.Level > LogLevel.Debug && entry.Message.Contains(CannedBackend.DefaultName, StringComparison.Ordinal))
                .Where(entry => entry.Level == LogLevel.Information || entry.Message.Contains(Another, StringComparison.Ordinal))
                .Select(entry => (entry.Level, entry.Message.Split(' ').FirstOrDefault(word => word is "1" or "2") ?? "none")),
        ];
    }

    [Test]
    public async Task A_feed_in_another_backend_is_served_up_to_its_serving_limit()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var feed = await ServedFeed.OfFive(store);
        await PutIn(store, feed.FeedId, Another);

        var page = await feed.Page(await feed.CursorAfter(5));
        Assert.That((page.Entries.Count, page.HasMore), Is.EqualTo((0, false)));
        Assert.That((await feed.Page(await feed.CursorAfter(3))).Entries.Select(entry => entry.EntryId), Is.EqualTo((await feed.Stored()).Skip(3).Select(entry => entry.EntryId)));
    }

    /// <summary>The accepted business dates of a store, which a test writes itself.</summary>
    private sealed class BusinessDates(string store)
    {
        public async Task Accept(BusinessDate date)
        {
            await using var context = Contexts(store).Create();
            context.AcceptedBusinessDates.Add(new Store.AcceptedBusinessDateRecord { BusinessDate = date, AcceptedAt = Now });
            await context.SaveChangesAsync();
        }
    }
}
