using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests.Support;

/// <summary>
/// What the tests of the ledger share: a test database, fresh unless the test needs no core of its own; a clock that the test
/// controls, which stands at 15:00 on 2027-03-01 in the bank's time zone; and the ledger's operations over both.
/// </summary>
public abstract class LedgerFixture
{
    /// <summary>The first business date of the tests.</summary>
    protected static readonly BusinessDate First = BusinessDate.Of(2027, 3, 1);

    protected static readonly DateTimeOffset Afternoon = new(2027, 3, 1, 2, 0, 0, TimeSpan.Zero);

    /// <summary>The lock time-out of a test of a lock that is not granted (CL1 R32).</summary>
    protected static readonly TimeSpan Short = TimeSpan.FromMilliseconds(200);

    protected static readonly BankTimeZone Zone = FirstBusinessDate.Zone;

    private TestDatabase? _database;

    protected TestDatabase Database => _database ?? throw new InvalidOperationException("The test made no database.");

    /// <summary>Whether the test has made a database, or has taken the shared one.</summary>
    protected bool HasADatabase => _database is not null;

    protected FakeTimeProvider Clock { get; } = new(Afternoon);

    protected ListLogger<FirstBusinessDateSetting> StepLog { get; } = new();

    /// <summary>
    /// Whether the test gives lines accounts of its own making, which nobody opened (CL3 R18). It runs on a fresh database then, and runs
    /// the check of the ledger without that of the subledger (CL7 R24).
    /// </summary>
    private bool _makesUpAccounts;

    /// <summary>
    /// Whether the test wrote rows past the ledger, into a fresh database, which its books do not survive. The checks are not run on them.
    /// </summary>
    protected bool WroteWrongRows { get; set; }

    /// <summary>After each test the history is whole (CL1 R31), and so are the books (CL3 R28) and the subledger (CL7 R24).</summary>
    [TearDown]
    public async Task TheHistoryAndTheBooksAreWhole()
    {
        if (_database is not null)
        {
            await using var database = _database;
            if (WroteWrongRows)
            {
                return;
            }

            Assert.That(await BusinessDateHistory.Problems(database), Is.Empty);
            Assert.That(await LedgerBooks.Problems(database), Is.Empty);
            if (!_makesUpAccounts)
            {
                Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
            }
        }
    }

    /// <summary>Makes the test's database, with no first business date.</summary>
    protected async Task Empty() => _database = await TestRun.FreshDatabase();

    /// <summary>Makes the test's database, a core in fast-forward.</summary>
    /// <param name="currencies">The codes of its ledger currencies.</param>
    protected async Task InFastForward(params string[] currencies) => _database = await Started(CalendarMode.FastForward, currencies);

    /// <summary>The same, with this first business date.</summary>
    protected async Task InFastForwardFrom(BusinessDate first, params string[] currencies) => _database = await Started(CalendarMode.FastForward, currencies, first);

    /// <summary>Makes the test's database, a core in fast-forward that keeps its books in NZD, for a test that gives lines accounts of its own making.</summary>
    protected async Task InFastForwardWithMadeUpAccounts()
    {
        await InFastForward("NZD");
        _makesUpAccounts = true;
    }

    /// <summary>Makes the test's database, a core on the real calendar.</summary>
    /// <param name="currencies">The codes of its ledger currencies.</param>
    protected async Task OnTheRealCalendar(params string[] currencies) => _database = await Started(CalendarMode.RealCalendar, currencies);

    private Task<TestDatabase> Started(CalendarMode mode, string[] currencies, BusinessDate? first = null) =>
        TestRun.FreshDatabase(first: new FirstBusinessDate(first ?? First, mode, Clock), currencies: [.. currencies.Select(Currency.FromCode)]);

    /// <summary>
    /// Takes the shared test database, a core in fast-forward that keeps every currency, for a test that closes no date and gives no
    /// line an account.
    /// </summary>
    protected async Task OnTheSharedDatabase() => _database = await TestRun.SharedDatabase();

    /// <summary>The business date of the shared test database.</summary>
    protected static BusinessDate Today => FirstBusinessDate.Shared.Date;

    protected ModuleTransactions Transactions(TimeSpan? lockTimeout = null) => LedgerStore.Transactions(Database.Core, lockTimeout);

    protected FirstBusinessDateSetting Step(TimeSpan? lockTimeout = null) => new(Transactions(lockTimeout), Zone, Clock, StepLog);

    protected BankCalendar Calendar { get; set; } = new(Zone, EodStartTime.Midnight);

    protected BusinessDateTaking Taking => new(Calendar, Clock);

    /// <summary>Takes the business date in a use case that does nothing else.</summary>
    protected Task<UseCaseOutcome<TakeBusinessDateOutcome>> Take(TimeSpan? lockTimeout = null) => Transactions(lockTimeout).Run(Taking.Take, CancellationToken.None);

    /// <summary>A use case that has taken the business date and is held open by the test (R32).</summary>
    protected HeldUseCase<TakeBusinessDateOutcome> HeldChange() => new(Transactions(TimeSpan.FromSeconds(30)), Taking.Take);

    protected ListLogger<BusinessDateClosing> ClosingLog { get; } = new();

    protected BusinessDateClosing Closing(TimeSpan? lockTimeout = null) => new(Transactions(lockTimeout), Calendar, Clock, ClosingLog);

    /// <summary>Closes the business date by the two operations of the ledger, one after the other, as a run of EOD with no step does.</summary>
    protected async Task Close(BusinessDate date)
    {
        Assert.That(await Closing().Start(date, CancellationToken.None), Is.EqualTo(new StartCloseOutcome.Started()));
        Assert.That(await Closing().Finish(date, CancellationToken.None), Is.EqualTo(new FinishCloseOutcome.Closed(date.AddDays(1))));
    }

    /// <summary>A day of a core in fast-forward: day 1 is its first business date, day 2 the date after it, and so on (CL4).</summary>
    protected static BusinessDate Day(int day) => First.AddDays(day - 1);

    /// <summary>Moves the business date on to a day of a core in fast-forward, by closes (CL1 R30).</summary>
    protected async Task OnDay(int day)
    {
        for (var date = (await Picture()).Current!.Date; date != Day(day); date = date.AddDays(1))
        {
            await Close(date);
        }
    }

    protected ListLogger<CloseRequesting> RequestLog { get; } = new();

    protected CloseRequesting Requesting(TimeSpan? lockTimeout = null) => new(Transactions(lockTimeout), Taking, Clock, RequestLog);

    /// <summary>Asks for the close of the date, as the operator <c>local</c>.</summary>
    protected Task<RequestCloseOutcome> Request(BusinessDate date) => Requesting().Request(date, "local", CancellationToken.None);

    protected async Task<IReadOnlyList<CloseRequestRecord>> Requests()
    {
        await using var context = Context();
        return await context.CloseRequests.AsNoTracking().OrderBy(row => row.BusinessDate).ToListAsync();
    }

    protected ListLogger<CloseRequestsForEod> EndingLog { get; } = new();

    /// <summary>What EOD asks of the close requests (PE3 R9).</summary>
    protected CloseRequestsForEod RequestsForEod(TimeSpan? lockTimeout = null) => new(LedgerStore.Contexts(Database.Core, lockTimeout), Clock, EndingLog);

    protected ListLogger<CurrencyKeeping> KeepingLog { get; } = new();

    /// <summary>The use case that keeps a currency.</summary>
    /// <param name="time">The clock that it reads itself, when it is not the clock of the test.</param>
    /// <param name="lockTimeout">The lock time-out, when it is not the usual one.</param>
    protected CurrencyKeeping Keeping(TimeProvider? time = null, TimeSpan? lockTimeout = null) => new(Transactions(lockTimeout), Taking, time ?? Clock, KeepingLog);

    protected ListLogger<GlAccountOpening> OpeningLog { get; } = new();

    /// <summary>The use case that opens a GL account.</summary>
    /// <param name="time">The clock that it reads itself, when it is not the clock of the test.</param>
    protected GlAccountOpening Opening(TimeProvider? time = null) => new(Transactions(), Taking, time ?? Clock, OpeningLog);

    protected ChartReading Chart => new(LedgerStore.Contexts(Database.Core));

    protected BusinessDateReading Reading => new(LedgerStore.Contexts(Database.Core), Calendar, Clock);

    protected Task<BusinessDatePicture> Picture() => Reading.Picture(CancellationToken.None);

    protected LedgerDbContext Context() => LedgerStore.Contexts(Database.Core).Create();

    protected async Task<FirstBusinessDateRecord?> Record()
    {
        await using var context = Context();
        return await context.FirstBusinessDates.AsNoTracking().SingleOrDefaultAsync();
    }

    /// <summary>The history, by date and then in the order of the states.</summary>
    protected async Task<IReadOnlyList<(BusinessDate Date, BusinessDateState State, DateTimeOffset At)>> History()
    {
        await using var context = Context();
        var rows = await context.BusinessDateChanges.AsNoTracking().ToListAsync();
        return [.. rows.OrderBy(row => row.BusinessDate).ThenBy(row => row.State).Select(row => (row.BusinessDate, row.State, row.ChangedAt))];
    }
}
