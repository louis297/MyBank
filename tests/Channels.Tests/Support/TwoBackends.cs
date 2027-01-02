using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.CarryingOver;
using MyBank.Channels.Intake;
using MyBank.Channels.Store;
using MyBank.Payments.Store;
using MyBank.Payments.Waiting;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests.Support;

/// <summary>
/// A bank whose feeds are in one canned backend and are to go on in another (CO2 R29), on a database of its own. Both backends have the business date 2026-12-08,
/// which the bank has accepted.
/// </summary>
public sealed class TwoBackends : IAsyncDisposable
{
    /// <summary>The name of the backend that the feeds leave.</summary>
    public const string Left = CannedBackend.DefaultName;

    /// <summary>The name of the backend that they go on in.</summary>
    public const string Next = "next";

    public static readonly BusinessDate A = BusinessDate.Of(2026, 12, 8);

    private TwoBackends(TestDatabase database)
    {
        Database = database;
        Payments = new PaymentsOfTest(database.Payments);
    }

    public TestDatabase Database { get; }

    /// <summary>The module connection string of Channels.</summary>
    public string Store => Database.Channels;

    internal PaymentsOfTest Payments { get; }

    public CannedBackend Leaving { get; } = new(Left) { BusinessDate = A };

    public CannedBackend Arriving { get; } = new(Next) { BusinessDate = A };

    public static async Task<TwoBackends> Start()
    {
        var bank = new TwoBackends(await TestRun.FreshDatabase());
        await bank.Accept(A);
        return bank;
    }

    /// <summary>Writes a business date that the bank took as right.</summary>
    public async Task Accept(BusinessDate date)
    {
        await using var context = Contexts(Store).Create();
        context.AcceptedBusinessDates.Add(new AcceptedBusinessDateRecord { BusinessDate = date, AcceptedAt = Now });
        await context.SaveChangesAsync();
    }

    /// <summary>Holds the bank at a jump of the business date.</summary>
    public async Task Hold(BusinessDate date)
    {
        await using var context = Contexts(Store).Create();
        context.BusinessDateJumps.Add(new BusinessDateJumpRecord { FromDate = A, ToDate = date, SeenAt = Now });
        await context.SaveChangesAsync();
    }

    /// <summary>
    /// A feed that is ready to leave and can go on: a credit for each amount above zero and a debit for each below, booked on 2026-12-05, taken in and agreed with the
    /// date A. In the other backend the account has the balance from one opening movement, or no activity when the balance is zero.
    /// </summary>
    public async Task<(string Account, int FeedId)> Feed(string currency = "NZD", params decimal[] amounts)
    {
        var (account, feedId) = await StartedFeed(Store, currency);
        var left = Leaving.Account(account, currency);
        foreach (var (amount, index) in amounts.Select((amount, index) => (amount, index)))
        {
            Book(left, $"L{index + 1}", amount);
        }

        Assert.That(await IntakeRunTests.Run(Store, Leaving, feedId, businessDate: A), Is.EqualTo(RunEnd.Done));
        var next = Arriving.Account(account, currency);
        if (amounts.Sum() != 0m)
        {
            Book(next, "opening", amounts.Sum());
        }

        return (account, feedId);
    }

    public static void Book(CannedAccount account, string id, decimal amount)
    {
        if (amount > 0m)
        {
            account.Credit(id, amount);
        }
        else
        {
            account.Debit(id, -amount);
        }
    }

    /// <summary>The check of a carry-over in a host whose backend is the one that the feeds go on in, or the one given, or none.</summary>
    public CarryOverChecking Checking(bool onTheNext = true, bool withABackend = true) => new(
        Contexts(Store),
        new WaitingWorkReading(PaymentsStore.Contexts(Database.Payments)),
        !withABackend ? null : onTheNext ? new IntakeBackend(Arriving, Arriving) : new IntakeBackend(Leaving, Leaving));

    public Task<CarryOverCheckOutcome> Check(bool onTheNext = true, bool withABackend = true) =>
        Checking(onTheNext, withABackend).Check(Left, Next, CancellationToken.None);

    /// <summary>What the use case logged.</summary>
    public ListLogger<Channels.CarryingOver.CarryingOver> Log { get; } = new();

    /// <summary>The carry-over in a host whose backend is the one that the feeds go on in, or the one given, or none.</summary>
    public Channels.CarryingOver.CarryingOver Over(IntakeBackend? backend, TimeSpan? lockTimeout = null) => new(
        ChannelsStore.Contexts(Store, lockTimeout), new WaitingWorkReading(PaymentsStore.Contexts(Database.Payments)), backend, new FakeTimeProvider(CarriedOverAt), Log);

    /// <summary>When a carry-over of these tests is made.</summary>
    public static readonly DateTimeOffset CarriedOverAt = Now.AddHours(1);

    public Task<CarryOverOutcome> CarryOver(string from = Left, string to = Next) =>
        Over(new IntakeBackend(Arriving, Arriving)).CarryOver(from, to, "ana", CancellationToken.None);

    /// <summary>The feeds are carried over.</summary>
    public async Task<Domain.CarryOver> CarriedOver()
    {
        var outcome = await CarryOver();
        Assert.That(outcome, Is.InstanceOf<CarryOverOutcome.CarriedOver>());
        return ((CarryOverOutcome.CarriedOver)outcome).Done;
    }

    /// <summary>One run of intake over a feed in the backend that the feeds go on in.</summary>
    public Task<RunEnd> RunInTheNext(int feedId, BusinessDate? date = null) => IntakeRunTests.Run(Store, Arriving, feedId, businessDate: date ?? A);

    /// <summary>The records of the store, by their feeds.</summary>
    public async Task<IReadOnlyList<FeedCarryOverRecord>> Records()
    {
        await using var context = Contexts(Store).Create();
        return await context.FeedCarryOvers.AsNoTracking().OrderBy(record => record.FeedId).ThenBy(record => record.CarriedOverAt).ToListAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Payments.Dispose();
        await Database.DisposeAsync();
    }
}
