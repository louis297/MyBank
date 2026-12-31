using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Openings;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;
using AnnualRate = MyBank.Core.Products.Domain.AnnualRate;
using DayCountWord = MyBank.Core.Products.Domain.DayCountWord;
using DormancyPeriod = MyBank.Core.Products.Domain.DormancyPeriod;
using ProductCode = MyBank.Core.Products.Domain.ProductCode;
using StoreWords = MyBank.Core.Accounts.Store.StoreWords;
using Tier = MyBank.Core.Products.Domain.Tier;
using Tiers = MyBank.Core.Products.Domain.Tiers;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>
/// What the tests of Core.Accounts share: a test database; a clock that the test controls, which stands at 15:00 on 2027-03-01 in the
/// bank's time zone; and the use cases and the reads over both.
/// </summary>
public abstract class AccountsFixture
{
    /// <summary>The first business date of a core in fast-forward.</summary>
    protected static readonly BusinessDate First = BusinessDate.Of(2027, 3, 1);

    protected static readonly DateTimeOffset Afternoon = new(2027, 3, 1, 2, 0, 0, TimeSpan.Zero);

    protected static readonly Currency Nzd = Currency.FromCode("NZD");
    protected static readonly Currency Usd = Currency.FromCode("USD");
    protected static readonly Currency Jpy = Currency.FromCode("JPY");

    /// <summary>The business date of the shared test database.</summary>
    protected static BusinessDate Today => FirstBusinessDate.Shared.Date;

    protected static readonly CustomerContent Aroha = new(CustomerKind.Person, CustomerName.Of("Aroha Ngata"));
    protected static readonly CustomerContent Kauri = new(CustomerKind.Organisation, CustomerName.Of("Kauri Timber Limited"));

    /// <summary>The lock time-out of an opening that the test lets wait.</summary>
    protected static readonly TimeSpan Patient = TimeSpan.FromSeconds(30);

    /// <summary>The lock time-out of a use case that is to give up while the test holds the lock.</summary>
    protected static readonly TimeSpan Brief = TimeSpan.FromMilliseconds(200);

    private TestDatabase? _database;
    private BusinessDate? _businessDate;

    protected TestDatabase Database => _database ?? throw new InvalidOperationException("The test made no database.");

    /// <summary>The business date on which the test's database stands, as the fixture set it or moved it on.</summary>
    protected BusinessDate BusinessDateNow => _businessDate ?? throw new InvalidOperationException("The test's database has no business date.");

    protected FakeTimeProvider Clock { get; } = new(Afternoon);

    protected ListLogger<CustomerOpening> CustomerLog { get; } = new();

    protected ListLogger<AccountOpening> AccountLog { get; } = new();

    /// <summary>The account number rule of the test: New Zealand's as the hosts compose it, unless the test has another.</summary>
    protected IAccountNumberRule Rule { get; set; } = NewZealandAccountNumberRule.OfTheNewCore;

    /// <summary>Whether the test wrote rows past the code, which the checks after it would find. Only on a database of its own (CL6 R18).</summary>
    protected bool WroteWrongRows { get; set; }

    /// <summary>Whether the test made postings of interest with nothing of Core.Interest beside them, which the check of interest would find. Only on a database of its own.</summary>
    protected bool PostsInterestAlone { get; set; }

    /// <summary>
    /// After each test the history is whole (CL1 R31), and so are the runs of EOD (PE3 R30), the books (CL3 R28), the subledger (CL7 R24), the
    /// products (PE1 R24) and the interest (PE2 R37).
    /// </summary>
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
            Assert.That(await EodRuns.Problems(database), Is.Empty);
            if (!PostsInterestAlone)
            {
                Assert.That(await InterestBooks.Problems(database), Is.Empty);
            }

            Assert.That(await LedgerBooks.Problems(database), Is.Empty);
            Assert.That(await SubledgerBooks.Problems(database, Rule), Is.Empty);
            Assert.That(await ProductBooks.Problems(database), Is.Empty);
        }
    }

    /// <summary>Makes the test's database, with no first business date.</summary>
    protected async Task Empty() => _database = await TestRun.FreshDatabase();

    /// <summary>Makes the test's database, a core in fast-forward that keeps its books in NZD, and in these currencies.</summary>
    protected Task InFastForward(params Currency[] others) => InFastForwardFrom(First, others);

    /// <summary>The same, with this first business date.</summary>
    protected async Task InFastForwardFrom(BusinessDate first, params Currency[] others)
    {
        _database = await TestRun.FreshDatabase(first: new FirstBusinessDate(first, CalendarMode.FastForward, Clock), currencies: [Nzd, .. others]);
        _businessDate = first;
    }

    /// <summary>Makes the test's database, a core in fast-forward whose first business date is 2026-11-01, as the examples of PE5 have it.</summary>
    protected Task InNovember() => InFastForwardFrom(November(1));

    /// <summary>A day of November 2026.</summary>
    protected static BusinessDate November(int day) => BusinessDate.Of(2026, 11, day);

    /// <summary>Takes the shared test database, for a test that closes no date and asserts no number that the core issued.</summary>
    protected async Task OnTheSharedDatabase()
    {
        _database = await TestRun.SharedDatabase();
        _businessDate = Today;
    }

    /// <summary>Starts the close of the business date, and does not finish it: the core takes no business.</summary>
    protected async Task StartAlone() => Assert.That(await Closing().Start(First, CancellationToken.None), Is.InstanceOf<StartCloseOutcome.Started>());

    /// <summary>A day of a core in fast-forward, of which the first business date is day 1.</summary>
    protected static BusinessDate Day(int day) => First.AddDays(day - 1);

    /// <summary>Moves the business date on to a day of a core in fast-forward, by runs of EOD (PE3 R29).</summary>
    protected Task OnDay(int day) => OnDate(Day(day));

    /// <summary>Moves the business date on to this one, by runs of EOD (PE3 R29).</summary>
    protected async Task OnDate(BusinessDate date)
    {
        var picture = await new BusinessDateReading(LedgerStore.Contexts(Database.Core), Calendar, Clock).Picture(CancellationToken.None);
        await Database.MoveTheBusinessDateOn(date.ToDateOnly().DayNumber - picture.Current!.Date.ToDateOnly().DayNumber, Clock);
        _businessDate = date;
    }

    /// <summary>Closes every business date up to this one, each by a run of EOD with these steps and no other, and so moves the business date on to the one after it.</summary>
    protected async Task RunUpTo(BusinessDate last, params IEodStep[] steps)
    {
        using var meters = new Meters();
        var running = new EodRunning(
            Closing(), new RunRecord(Transactions(), EodStore.Contexts(Database.Core), Clock), new EodSteps(steps), meters, NullLogger<EodRunning>.Instance);
        for (var date = BusinessDateNow; date <= last; date = date.AddDays(1))
        {
            Assert.That(await running.Run(date, CancellationToken.None, CancellationToken.None), Is.InstanceOf<EodRunOutcome.Closed>(), $"the run of {date}");
            _businessDate = date.AddDays(1);
        }
    }

    protected BusinessDateClosing Closing(TimeSpan? lockTimeout = null) => new(Transactions(lockTimeout), Calendar, Clock, NullLogger<BusinessDateClosing>.Instance);

    protected static BankCalendar Calendar { get; } = new(FirstBusinessDate.Zone, EodStartTime.Midnight);

    protected BusinessDateTaking Taking => new(Calendar, Clock);

    protected ModuleTransactions Transactions(TimeSpan? lockTimeout = null) => LedgerStore.Transactions(Database.Core, lockTimeout);

    /// <summary>A request id that no other test has.</summary>
    protected static RequestId NewRequest() => AccountsFixtures.RequestId();

    protected Task<OpenCustomerOutcome> OpenCustomer(
        RequestId request, CustomerContent content, string askedBy = "local", TimeSpan? lockTimeout = null, TimeProvider? time = null) =>
        new CustomerOpening(Transactions(lockTimeout), Taking, time ?? Clock, CustomerLog).Open(request, content, AskedBy.Of(askedBy), CancellationToken.None);

    /// <summary>Opens a customer of the test's own, and gives its number.</summary>
    protected async Task<CustomerNumber> Customer(CustomerContent? content = null)
    {
        var outcome = await OpenCustomer(NewRequest(), content ?? Aroha);
        Assert.That(outcome, Is.InstanceOf<OpenCustomerOutcome.Opened>());
        return ((OpenCustomerOutcome.Opened)outcome).Number;
    }

    protected ChartReading Chart => new(LedgerStore.Contexts(Database.Core));

    /// <summary>A liability that accounts stand under, of the test's own.</summary>
    protected Task<GlAccountNumber> Deposits(Currency? currency = null) => Database.OpenGlAccount(GlAccountType.Liability, currency ?? Nzd, hasSubledger: true, clock: Clock);

    /// <summary>An asset, of the test's own. No account stands under it.</summary>
    protected Task<GlAccountNumber> Cash(Currency? currency = null) => Database.OpenGlAccount(GlAccountType.Asset, currency ?? Nzd, clock: Clock);

    /// <summary>A plain product of the test's own, which pays no interest.</summary>
    /// <param name="currency">Its currency. None is NZD.</param>
    /// <param name="under">The liability that its accounts stand under. None is one of its own.</param>
    /// <param name="dormancyPeriod">The dormancy period that it sets, in days, or none.</param>
    protected Task<ProductCode> Product(Currency? currency = null, GlAccountNumber? under = null, int? dormancyPeriod = null) =>
        Database.OpenProduct(currency ?? Nzd, under, clock: Clock, dormancyPeriod: dormancyPeriod is { } days ? DormancyPeriod.Of(days) : null);

    /// <summary>A savings product of the test's own in NZD, which pays 3.65 a year by actual/365.</summary>
    /// <param name="under">The liability that its accounts stand under. None is one of its own.</param>
    /// <param name="dormancyPeriod">The dormancy period that it sets, in days, or none.</param>
    protected Task<ProductCode> Savings(GlAccountNumber? under = null, int? dormancyPeriod = null) =>
        Database.OpenProduct(
            Nzd, under, DayCountWord.Of("actual365"), Tiers.Of(Tier.Of(Money.Zero(Nzd), AnnualRate.Of(3.65m))), Clock,
            dormancyPeriod: dormancyPeriod is { } days ? DormancyPeriod.Of(days) : null);

    /// <summary>What an opening of an account of a customer of the test's own under a plain product in NZD says.</summary>
    protected async Task<AccountContent> Content() => new(await Customer(), await Product());

    protected Task<OpenAccountOutcome> OpenAccount(
        RequestId request, AccountContent content, string askedBy = "local", TimeSpan? lockTimeout = null, TimeProvider? time = null) =>
        new AccountOpening(Transactions(lockTimeout), Taking, new ProductReading(ProductsStore.Contexts(Database.Core)), Rule, time ?? Clock, AccountLog).Open(request, content, AskedBy.Of(askedBy), CancellationToken.None);

    /// <summary>Opens an account of the test's own, and gives its number.</summary>
    protected async Task<AccountNumber> Account(AccountContent content)
    {
        var outcome = await OpenAccount(NewRequest(), content);
        Assert.That(outcome, Is.InstanceOf<OpenAccountOutcome.Opened>());
        return ((OpenAccountOutcome.Opened)outcome).Number;
    }

    /// <summary>
    /// Writes an account of CL past the use cases, one that was opened before there were products, with its balance row, and gives its number (PE1
    /// R23). Only on a database of the test's own. The number is the last that the rule gives.
    /// </summary>
    protected async Task<AccountNumber> AnAccountOfCl(CustomerNumber customer, GlAccountNumber under, RequestId request)
    {
        var number = AccountNumber.Of("99-0001-0989981-000");
        Assert.That(Rule.Read(number.Value), Is.EqualTo(number));
        await using var context = Context();
        var account = new AccountRecord
        {
            AccountNumber = number.Value, CustomerNumber = customer.Value, Currency = Nzd, GlAccountNumber = under.Value, OpenedOn = First, OpenedBy = "local", OpenedAt = Afternoon,
            RequestId = request.Value,
        };
        context.Add(account);
        await context.SaveChangesAsync();
        context.Add(AccountBalanceRecord.Of(account, AccountBalance.OfANewAccount(Nzd, First)));
        await context.SaveChangesAsync();
        return number;
    }

    /// <summary>
    /// Begins two openings of a series, and lets them go on once both have looked for a repeat and wait for the row of the series.
    /// </summary>
    protected async Task<T[]> AtOnce<T>(NumberSeries series, Func<Task<T>> one, Func<Task<T>> other)
    {
        Task<T>[] both;
        await using (var held = await HeldSeries.Take(Database, StoreWords.Of(series)))
        {
            both = [one(), other()];
            await held.UntilWaiting(2);
        }

        return await Task.WhenAll(both);
    }

    protected AccountsDbContext Context() => AccountsStore.Contexts(Database.Core).Create();

    /// <summary>The rows of the customers that the requests opened.</summary>
    protected async Task<IReadOnlyList<CustomerRecord>> CustomerRows(params RequestId[] requests)
    {
        await using var context = Context();
        var ids = requests.Select(request => request.Value).ToList();
        return await context.Customers.AsNoTracking().Where(row => ids.Contains(row.RequestId)).OrderBy(row => row.CustomerNumber).ToListAsync();
    }

    /// <summary>The rows of the accounts that the requests opened, in the order of their account ids.</summary>
    protected async Task<IReadOnlyList<AccountRecord>> AccountRows(params RequestId[] requests)
    {
        await using var context = Context();
        var ids = requests.Select(request => request.Value).ToList();
        return await context.Accounts.AsNoTracking().Where(row => ids.Contains(row.RequestId)).OrderBy(row => row.AccountId).ToListAsync();
    }

    /// <summary>The balance that the balance row of an account holds, or null when it has no such row.</summary>
    protected async Task<AccountBalance?> BalanceRow(AccountNumber number)
    {
        await using var context = Context();
        var row = await context.AccountBalances.AsNoTracking()
            .SingleOrDefaultAsync(its => context.Accounts.Any(account => account.AccountId == its.AccountId && account.AccountNumber == number.Value));
        return row?.Balance();
    }

    /// <summary>How many balance rows there are.</summary>
    protected async Task<int> BalanceRows()
    {
        await using var context = Context();
        return await context.AccountBalances.CountAsync();
    }

    /// <summary>The count of a series.</summary>
    protected async Task<int> Count(NumberSeries series)
    {
        await using var context = Context();
        return (await context.NumberSeries.AsNoTracking().SingleAsync(row => row.Series == series)).Taken;
    }

    /// <summary>Sets the count of a series past the use cases, as the owner login, to reach the end of it (R18).</summary>
    protected async Task SetCount(NumberSeries series, int taken) =>
        Assert.That(await ErrorOf(Database.Owner, $"UPDATE core.NumberSeries SET Taken = {taken} WHERE Series = N'{StoreWords.Of(series)}'"), Is.Null);
}
