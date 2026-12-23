using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Customers;
using MyBank.Channels.Domain;
using MyBank.Channels.Feeds;
using MyBank.Channels.Intake;
using MyBank.Channels.Store;
using MyBank.Payments;
using MyBank.Primitives;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests.Support;

/// <summary>
/// A feed of a test's own, given to a corporate customer of its own, that the canned backend fills through runs of
/// intake (CH3, "Test list").
/// </summary>
internal sealed class ServedFeed
{
    private readonly string _connectionString;
    private readonly CannedBackend _backend = new();

    private ServedFeed(string connectionString, string caller, string account, int feedId, string currency)
    {
        _connectionString = connectionString;
        Caller = caller;
        Account = account;
        FeedId = feedId;
        Canned = _backend.Account(account, currency);
        Reading = new FeedReading(Contexts(connectionString), Log);
    }

    /// <summary>The corporate customer the account is given to.</summary>
    public string Caller { get; }

    public string Account { get; }

    public int FeedId { get; }

    public CannedAccount Canned { get; }

    public FakeTimeProvider Time { get; } = new(Now);

    public ListLogger<FeedReading> Log { get; } = new();

    public FeedReading Reading { get; }

    /// <summary>The business date that each run is given, or none (CH8 R12).</summary>
    public BusinessDate? BusinessDate { get; set; }

    /// <summary>What the runs of intake logged.</summary>
    public ListLogger<IntakeRun> RunLog { get; } = new();

    /// <summary>A feed with no entry, given to the caller, or to a new corporate customer.</summary>
    public static async Task<ServedFeed> Empty(string connectionString, string currency = "NZD", string? caller = null)
    {
        caller ??= await MadeCustomer(connectionString);
        var (account, feedId) = await StartedFeed(connectionString, currency);
        await new AccountGiving(Contexts(connectionString), new FakeTimeProvider(Now)).Give(caller, account, "test", CancellationToken.None);
        return new ServedFeed(connectionString, caller, account, feedId, currency);
    }

    /// <summary>"The feed" of the test list: five entries, all served, with the balances 100.00, 70.00, 120.00, 100.00 and 125.00.</summary>
    public static async Task<ServedFeed> OfFive(string connectionString, string? caller = null)
    {
        var feed = await Empty(connectionString, caller: caller);
        feed.Canned.Credit("1", 100m).Debit("2", 30m).Credit("3", 50m).Debit("4", 20m).Credit("5", 25m);
        await feed.Run();
        return feed;
    }

    /// <summary>
    /// "The feed" of CH8's test list, before its first run: the same five amounts, booked on 2026-12-05, twice on the 6th
    /// and twice on the 8th, with the business date 2026-12-08.
    /// </summary>
    public static async Task<ServedFeed> OfFourDates(string connectionString, string? caller = null)
    {
        var feed = await Empty(connectionString, caller: caller);
        feed.Canned
            .Credit("1", 100m, booked: December(5))
            .Debit("2", 30m, booked: December(6)).Credit("3", 50m, booked: December(6))
            .Debit("4", 20m, booked: December(8)).Credit("5", 25m, booked: December(8));
        feed.BusinessDate = December(8);
        return feed;
    }

    public static BusinessDate December(int day) => Primitives.BusinessDate.Of(2026, 12, day);

    /// <summary>
    /// The same five entries in the store with the serving limit at 3 and no stop: a run took in the fourth and the fifth,
    /// and could not reach the backend for its last page.
    /// </summary>
    public static async Task<ServedFeed> OfFiveServedToThree(string connectionString)
    {
        var feed = await Empty(connectionString);
        feed.Canned.Credit("1", 100m).Debit("2", 30m).Credit("3", 50m);
        await feed.Run();
        feed.Canned.PageSize = 2;
        feed.Canned.Debit("4", 20m).Credit("5", 25m).Credit("6", 1m);
        feed.Canned.Override = position => position?.Text == "after:5" ? new ActivityAnswer.Unreachable("away") : null;
        await feed.Run();
        return feed;
    }

    /// <summary>What intake asks for what it knows of a booking. With none set, the activity carries no booking reference.</summary>
    public IKnownBookings? Bookings { get; set; }

    /// <summary>One run of intake over the feed.</summary>
    public Task<RunEnd> Run(Func<string>? statementIds = null) =>
        IntakePageTests.Run(_connectionString, _backend, FeedId, time: Time, bookings: Bookings, businessDate: BusinessDate, log: RunLog, statementIds: statementIds);

    /// <summary>One run with the business date, which is that of every run after it too.</summary>
    public Task<RunEnd> RunOn(int december)
    {
        BusinessDate = December(december);
        return Run();
    }

    /// <summary>The feed's row.</summary>
    public Task<FeedRecord> Row() => FeedById(_connectionString, FeedId);

    /// <summary>The feed's statement days, in the order of their dates.</summary>
    public Task<IReadOnlyList<StatementDayRecord>> Days() => StatementDays(_connectionString, FeedId);

    public Task<ReadFeedOutcome> Read(string? cursor = null, int limit = FeedRoute.MaxLimit, string? caller = null, string? account = null) =>
        Reading.Read(caller ?? Caller, AccountNumber.Of(account ?? Account), cursor, limit, CancellationToken.None);

    /// <summary>The page of a request that is answered with one.</summary>
    public async Task<FeedPage> Page(string? cursor = null, int limit = FeedRoute.MaxLimit)
    {
        var outcome = await Read(cursor, limit);
        Assert.That(outcome, Is.InstanceOf<ReadFeedOutcome.Page>());
        return ((ReadFeedOutcome.Page)outcome).Of;
    }

    public Task<IReadOnlyList<StatementEntryRecord>> Stored() => Entries(_connectionString, FeedId);

    /// <summary>The cursor of the place after the entry with the sequence number, made with the domain code.</summary>
    public async Task<string> CursorAfter(int sequenceNumber) =>
        Cursor.Write(Place.After(FeedId, sequenceNumber, (await Stored())[sequenceNumber - 1].EntryId));

    public IReadOnlyList<ListLogger<FeedReading>.Entry> Warnings => Log.At(LogLevel.Warning);
}
