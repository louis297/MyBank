using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Eod;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Interest.Accruals;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Comparisons;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.States;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Interest.WriteOffs;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Openings;
using MyBank.Core.Products.Rates;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;
using AccountRequestId = MyBank.Core.Accounts.Domain.RequestId;
using ProductRequestId = MyBank.Core.Products.Domain.RequestId;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>
/// What the tests of Core.Interest share: a core in fast-forward whose first business date is 2026-11-01, with the GL accounts and the product
/// "SNZD" of the spec, which pays 3.65; accounts that hold money; closes with their interest; and what they left in the tables.
/// </summary>
public abstract class InterestFixture
{
    protected static readonly BusinessDate First = BusinessDate.Of(2026, 11, 1);

    protected static readonly Currency Nzd = Currency.FromCode("NZD");

    /// <summary>The lock time-out of a use case that is to give up while the test holds the lock.</summary>
    protected static readonly TimeSpan Brief = TimeSpan.FromMilliseconds(200);

    /// <summary>The lock time-out of one that is to wait until the test lets the lock go.</summary>
    protected static readonly TimeSpan Patient = TimeSpan.FromSeconds(30);

    private static readonly DayCountWord Actual365 = DayCountWord.Of("actual365");

    private TestDatabase? _database;
    private GlAccountNumber? _cash;
    private GlAccountNumber? _deposits;
    private InterestGlAccounts? _pair;
    private GlAccountNumber? _taxPayable;
    private ProductCode? _snzd;
    private int _takenOn;

    protected TestDatabase Database => _database ?? throw new InvalidOperationException("The test made no database.");

    /// <summary>The clock of the test, at 15:00 on 2026-11-01 in the bank's time zone.</summary>
    protected FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 11, 1, 2, 0, 0, TimeSpan.Zero));

    /// <summary>The GL account <c>1010-NZD</c>: cash.</summary>
    protected GlAccountNumber Cash => _cash!;

    /// <summary>The GL account <c>2010-NZD</c>, which the accounts stand under.</summary>
    protected GlAccountNumber Deposits => _deposits!;

    /// <summary>The GL accounts <c>5010-NZD</c> and <c>2020-NZD</c>: interest expense and interest payable.</summary>
    protected InterestGlAccounts Pair => _pair!;

    /// <summary>The tax payable that the products of the test name (PE4 R4).</summary>
    protected GlAccountNumber TaxPayable => _taxPayable!;

    /// <summary>The product that pays 3.65 on every balance.</summary>
    protected ProductCode Snzd => _snzd!;

    protected InterestMeterListener Meter { get; } = new();

    protected ListLogger<Accruing> AccruingLog { get; } = new();

    protected ListLogger<Adjusting> AdjustingLog { get; } = new();

    protected ListLogger<Paying> PayingLog { get; } = new();

    protected ListLogger<PayingOffCycle> OffCycleLog { get; } = new();

    protected ListLogger<WritingOff> WritingOffLog { get; } = new();

    protected ListLogger<StateChanging> StateLog { get; } = new();

    protected ListLogger<TaxDataSetting> TaxDataLog { get; } = new();

    /// <summary>The tax rule of the core: that of the hosts, unless the test sets another before it starts.</summary>
    protected ITaxRule TaxRule { get; set; } = new NewZealandTaxRule();

    /// <summary>The log of what Core.Accounts does to a state.</summary>
    protected ListLogger<AccountStateChanging> ChangingLog { get; } = new();

    /// <summary>Whether the test wrote rows of interest or of tax past the code that the check of interest would not pass. Every other check is made all the same.</summary>
    protected bool WroteWrongInterest { get; set; }

    /// <summary>After each test the history, the books, the subledger and the products are whole.</summary>
    [TearDown]
    public async Task TheBooksAreWhole()
    {
        Meter.Dispose();
        await EndTheCore();
    }

    /// <summary>Makes another core, with a chart and a product of its own, once the books of the first are found whole. The test goes on with the second one alone.</summary>
    protected async Task StartASecondCore()
    {
        await EndTheCore();
        await Start();
    }

    private async Task EndTheCore()
    {
        if (_database is not null)
        {
            await using var database = _database;
            _database = null;
            Assert.That(await BusinessDateHistory.Problems(database), Is.Empty);
            Assert.That(await LedgerBooks.Problems(database), Is.Empty);
            Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
            Assert.That(await ProductBooks.Problems(database), Is.Empty);
            Assert.That(await EodRuns.Problems(database), Is.Empty);
            if (!WroteWrongInterest)
            {
                Assert.That(await InterestBooks.Problems(database, TaxRule, WithThatOfTheTests), Is.Empty);
            }
        }
    }

    /// <summary>The calendar mode of the test's core. A test sets another before it makes its database.</summary>
    protected CalendarMode Mode { get; set; } = CalendarMode.FastForward;

    /// <summary>Makes the test's database, with the chart and the product.</summary>
    /// <param name="first">The first business date, when it is a later one than 2026-11-01. The clock of the test moves on to it.</param>
    /// <param name="more">The currencies in which it keeps books beside NZD.</param>
    protected async Task Start(BusinessDate? first = null, params Currency[] more)
    {
        var from = first ?? First;
        Clock.Advance(TimeSpan.FromDays(from.ToDateOnly().DayNumber - First.ToDateOnly().DayNumber));
        _database = await TestRun.FreshDatabase(first: new FirstBusinessDate(from, Mode, Clock), currencies: [Nzd, .. more]);
        _cash = await Database.OpenGlAccount(GlAccountType.Asset, Nzd, clock: Clock);
        _deposits = await Database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true, clock: Clock);
        _pair = await Database.OpenInterestGlAccounts(Nzd, Clock);
        _taxPayable = await Database.OpenTaxPayable(Nzd, Clock);
        _snzd = await Product(Rate(3.65m));
    }

    /// <summary>The business date so many days after the first.</summary>
    protected internal static BusinessDate Day(int day) => First.AddDays(day - 1);

    protected static Money NzdOf(decimal amount) => Money.Of(amount, Nzd);

    protected static UnroundedAmount Unrounded(decimal amount) => UnroundedAmount.FromCalculation(amount, Nzd);

    /// <summary>One rate for every balance.</summary>
    protected static Tiers Rate(decimal rate) => TiersOf((0m, rate));

    protected static Tiers TiersOf(params (decimal From, decimal Rate)[] tiers) => Tiers.Of(tiers.Select(its => Tier.Of(NzdOf(its.From), AnnualRate.Of(its.Rate))));

    /// <summary>Opens a product of the test's own that pays interest by actual/365, and that sets a dormancy period when one is given.</summary>
    protected Task<ProductCode> Product(Tiers tiers, InterestGlAccounts? interestGlAccounts = null, DormancyPeriod? dormancyPeriod = null) =>
        Database.OpenProduct(Nzd, Deposits, Actual365, tiers, Clock, interestGlAccounts ?? Pair, TaxPayable, dormancyPeriod);

    /// <summary>Rates as the calculation of a test has them: from how many cents each holds, and thousandths of a percent.</summary>
    protected static Tiers TiersInMoney((long From, long Rate)[] tiers) => TiersOf([.. tiers.Select(tier => (tier.From / 100m, tier.Rate / 1000m))]);

    /// <summary>Changes the rates of a product from a date on.</summary>
    protected async Task ChangeRates(ProductCode product, BusinessDate from, Tiers tiers) => Assert.That(
        await new RateChanging(Transactions(), Taking, Clock, NullLogger<RateChanging>.Instance).Change(
            ProductRequestId.Of(AccountsFixtures.RequestId().Value), new RateChange(product, from, tiers), AskedBy.Of("local"), CancellationToken.None),
        Is.InstanceOf<ChangeRatesOutcome.Changed>());

    /// <summary>The day counts of a core that knows that of the tests too.</summary>
    protected static DayCounts WithThatOfTheTests { get; } = new(new Core.Products.Domain.Actual365(), new DayCountOfTheTests());

    /// <summary>Opens a product that pays 3.65 on every balance by the day count of the tests.</summary>
    protected async Task<ProductCode> ProductWithTheDayCountOfTheTests()
    {
        var opening = new ProductOpening(
            Transactions(), Taking, WithThatOfTheTests, new ChartReading(LedgerStore.Contexts(Database.Core)), Clock, NullLogger<ProductOpening>.Instance);
        var (code, content) = (
            ProductsFixtures.ProductCode(), ProductContent.Of(ProductName.Of("Of the tests"), Nzd, Deposits, true, DayCountOfTheTests.Called, Rate(3.65m), Pair, TaxPayable));
        Assert.That(await opening.Open(code, content, AskedBy.Of("local"), CancellationToken.None), Is.InstanceOf<OpenProductOutcome.Opened>());
        return code;
    }

    /// <summary>Opens a product of the test's own that pays no interest.</summary>
    protected Task<ProductCode> ProductThatPaysNone() => Database.OpenProduct(Nzd, Deposits, clock: Clock);

    /// <summary>Writes a product past the use case that pays interest and names no GL accounts of it, as one that was opened before there was interest.</summary>
    protected async Task<ProductCode> ProductOfBefore()
    {
        var (code, today, at) = (ProductsFixtures.ProductCode(), await Today(), Clock.GetUtcNow());
        await using var context = ProductsStore.Contexts(Database.Core).Create();
        context.Add(new ProductRecord
        {
            ProductCode = code.Value, Name = "Savings account", Currency = Nzd, GlAccountNumber = Deposits.Value, PaysInterest = true, DayCount = "actual365", OpenedOn = today,
            OpenedBy = "local", OpenedAt = at,
        });
        context.Add(new RateSetRecord { ProductCode = code.Value, RateSetNumber = 1, Currency = Nzd, HoldsFrom = today, SetOn = today, SetBy = "local", SetAt = at });
        context.Add(new RateTierRecord { ProductCode = code.Value, RateSetNumber = 1, Place = 1, Currency = Nzd, FromAmount = NzdOf(0m), AnnualRate = 3.65m });
        await context.SaveChangesAsync();
        return code;
    }

    /// <summary>Writes a product past the use case that pays interest and names no tax payable, as one that was opened before there was tax (PE4 R4).</summary>
    protected async Task<ProductCode> ProductOfPe2()
    {
        var (code, today, at) = (ProductsFixtures.ProductCode(), await Today(), Clock.GetUtcNow());
        await using var context = ProductsStore.Contexts(Database.Core).Create();
        context.Add(new ProductRecord
        {
            ProductCode = code.Value, Name = "Savings account", Currency = Nzd, GlAccountNumber = Deposits.Value, PaysInterest = true, DayCount = "actual365",
            InterestExpenseGlAccountNumber = Pair.Expense.Value, InterestPayableGlAccountNumber = Pair.Payable.Value, InterestHasSubledger = false,
            OpenedOn = today, OpenedBy = "local", OpenedAt = at,
        });
        context.Add(new RateSetRecord { ProductCode = code.Value, RateSetNumber = 1, Currency = Nzd, HoldsFrom = today, SetOn = today, SetBy = "local", SetAt = at });
        context.Add(new RateTierRecord { ProductCode = code.Value, RateSetNumber = 1, Place = 1, Currency = Nzd, FromAmount = NzdOf(0m), AnnualRate = 3.65m });
        await context.SaveChangesAsync();
        return code;
    }

    /// <summary>Opens an account of this customer under a product, SNZD unless another is given, and credits it with this.</summary>
    protected async Task<AccountNumber> AccountOf(CustomerNumber customer, decimal amount, ProductCode? product = null)
    {
        var account = await Database.OpenAccount(product ?? Snzd, customer, Clock);
        await Credit(account, amount);
        return account;
    }

    /// <summary>Opens an account under a product, SNZD unless another is given, and credits it with this when that is above zero.</summary>
    protected async Task<AccountNumber> AccountThatHolds(decimal amount, ProductCode? product = null)
    {
        var account = await Database.OpenAccount(product ?? Snzd, clock: Clock);
        if (amount > 0m)
        {
            await Credit(account, amount);
        }

        return account;
    }

    /// <summary>Takes an account on as at the day before the business date, under a product, SNZD unless another is given, with a balance and with what it had earned.</summary>
    protected async Task<AccountNumber> AccountTakenOn(decimal balance, decimal interest, ProductCode? product = null, CustomerNumber? customer = null)
    {
        var asAt = (await Today()).AddDays(-1);
        var account = new AccountToTakeOn
        {
            Number = TakingOnFixtures.NumberKeptElsewhere(++_takenOn),
            Customer = customer ?? await Database.OpenCustomer(clock: Clock),
            Product = product ?? Snzd,
            FirstOpenedOn = BusinessDate.Of(2025, 3, 22),
            UnusedSince = asAt,
            Balance = NzdOf(balance),
        };
        return await Database.TakeOnAccount(account, interest, Clock);
    }

    /// <summary>Writes an account past the use cases that has no product, as one that was opened before there were any, with its balance row.</summary>
    protected async Task<AccountNumber> AccountOfCl()
    {
        var (number, customer) = (AccountNumber.Of("99-0001-0989981-000"), await Database.OpenCustomer(clock: Clock));
        await using var context = AccountsStore.Contexts(Database.Core).Create();
        var account = new AccountRecord
        {
            AccountNumber = number.Value, CustomerNumber = customer.Value, Currency = Nzd, GlAccountNumber = Deposits.Value, OpenedOn = First, OpenedBy = "local",
            OpenedAt = Clock.GetUtcNow(), RequestId = AccountsFixtures.RequestId().Value,
        };
        context.Add(account);
        await context.SaveChangesAsync();
        context.Add(AccountBalanceRecord.Of(account, AccountBalance.OfANewAccount(Nzd, First)));
        await context.SaveChangesAsync();
        return number;
    }

    /// <summary>Opens a customer that has given the bank nothing for the tax office.</summary>
    protected Task<CustomerNumber> CustomerWithNoTaxData(CustomerKind kind = CustomerKind.Person, string name = "Customer of a test") =>
        Database.OpenCustomerWithNoTaxData(new CustomerContent(kind, CustomerName.Of(name)), Clock);

    /// <summary>Opens a customer whose tax data is this from the business date on.</summary>
    protected async Task<CustomerNumber> CustomerWith(TaxData taxData, CustomerKind kind = CustomerKind.Person, string name = "Customer of a test")
    {
        var customer = await CustomerWithNoTaxData(kind, name);
        Assert.That(await SetTaxData(customer, await Today(), taxData), Is.InstanceOf<SetTaxDataOutcome.Set>());
        return customer;
    }

    /// <summary>What a customer gave the bank: a tax number that the rule of the core reads or null, a chosen rate or null, and whether it is exempt.</summary>
    protected TaxData Given(string? taxNumber, decimal? chosenRate = null, bool exempt = false)
    {
        var number = TaxRule.Read(taxNumber);
        Assert.That(number?.Value, Is.EqualTo(taxNumber), "the rule reads the tax number");
        return new TaxData(number, chosenRate is { } rate ? TaxRate.Of(rate) : null, exempt);
    }

    /// <summary>Sets the tax data of a customer, as the operator ana, under a new request id unless one is given.</summary>
    protected Task<SetTaxDataOutcome> SetTaxData(
        CustomerNumber customer, BusinessDate holdsFrom, TaxData taxData, TaxDataRequestId? request = null, TimeSpan? lockTimeout = null, TimeProvider? time = null) =>
        new TaxDataSetting(Transactions(lockTimeout), Taking, Customers, TaxRule, time ?? Clock, TaxDataLog).Set(
            request ?? NewTaxDataRequest(), new TaxDataChange(customer, holdsFrom, taxData), AskedBy.Of("ana"), CancellationToken.None);

    /// <summary>Draws other tax data of a customer, and sets it on a business date, from that date or from one of the two weeks after it.</summary>
    private protected async Task GiveOtherTaxData(Random random, OwnCustomer customer, int date)
    {
        var from = date + random.Next(0, 15);
        long[] offered = customer.Kind == CustomerKind.Person ? [1_050, 1_750, 3_000, 3_300, 3_900] : [2_800, 3_300, 3_900];
        var chosen = offered[random.Next(offered.Length)];

        // How each is taxed is written down here, and not asked of the tax rule.
        var (taxData, treatment, rate) = random.Next(5) switch
        {
            0 => (TaxData.Nothing, "noTaxNumber", (long?)4_500),
            1 => (Given("49091850", exempt: true), "exempt", null),
            2 => (Given("49091850"), "defaultRate", customer.Kind == CustomerKind.Person ? 3_300 : 2_800),
            _ => (Given("49091850", chosen / 100m), "chosenRate", chosen),
        };
        Assert.That(
            await SetTaxData(customer.Number, Day(from), taxData), Is.EqualTo(new SetTaxDataOutcome.Set(TaxDataNumber.Of(customer.TaxData.Count + 1))));
        customer.TaxData.Add((from, treatment, rate));
    }

    /// <summary>A request id that no other request has.</summary>
    protected static TaxDataRequestId NewTaxDataRequest() => TaxDataRequestId.Of(AccountsFixtures.RequestId().Value);

    /// <summary>The tax data of a customer, or null when no customer has the number.</summary>
    protected Task<TaxDataOfACustomer?> TaxDataOf(CustomerNumber customer) => new TaxDataReading(
        InterestStore.Contexts(Database.Core), Customers, new BusinessDateReading(LedgerStore.Contexts(Database.Core), Calendar, Clock), TaxRule).Read(customer, CancellationToken.None);

    private CustomersReading Customers => new(AccountsStore.Contexts(Database.Core));

    /// <summary>Opens five accounts that each hold 1,000.00, which earns 0.10 a day.</summary>
    protected async Task<IReadOnlyList<AccountNumber>> FiveAccounts()
    {
        var accounts = new List<AccountNumber>();
        for (var at = 0; at < 5; at++)
        {
            accounts.Add(await AccountThatHolds(1000m));
        }

        return accounts;
    }

    /// <summary>Changes the state of an account by the use case, as the operator ana, under a new request id unless one is given.</summary>
    protected Task<StateChangeOutcome> AskFor(
        AccountState state, AccountNumber account, AccountRequestId? request = null, string reason = "Test change", TimeSpan? lockTimeout = null) =>
        new StateChanging(Transactions(lockTimeout), Taking, new AccountReading(AccountsStore.Contexts(Database.Core)), Changing, StateLog).Change(
            request ?? AccountsFixtures.RequestId(), new AccountStateChangeAsked(account, state, StatedReason.Of(reason)), AskedBy.Of("ana"), CancellationToken.None);

    private AccountStateChanging Changing => new(Taking, BackDated, Clock, ChangingLog);

    private BackDatedLinesReading BackDated => new(LedgerStore.Contexts(Database.Core));

    /// <summary>Changes the state of an account, past the use case that looks at its accrued interest.</summary>
    protected async Task ChangeState(AccountNumber account, AccountState state)
    {
        var (request, asked) = (AccountsFixtures.RequestId(), new AccountStateChangeAsked(account, state, StatedReason.Of("Test change")));
        var run = await Transactions().RecordOnce((transaction, token) => Changing.Change(transaction, request, asked, AskedBy.Of("local"), token), CancellationToken.None);
        Assert.That(((UseCaseOutcome<ChangeAccountStateOutcome>.Done)run).Value, Is.InstanceOf<ChangeAccountStateOutcome.Changed>());
    }

    /// <summary>Places a hold on an account.</summary>
    protected async Task Hold(AccountNumber account, decimal amount) => Assert.That(
        await new HoldPlacing(Transactions(), Taking, Clock, NullLogger<HoldPlacing>.Instance).Place(
            AccountsFixtures.RequestId(), account, NzdOf(amount), StatedReason.Of("Test hold"), AskedBy.Of("local"), CancellationToken.None),
        Is.InstanceOf<PlaceHoldOutcome.Placed>());

    protected async Task Freeze(AccountNumber account) => Assert.That(
        await new AccountFreezePlacing(Transactions(), Taking, Clock, NullLogger<AccountFreezePlacing>.Instance).Place(
            AccountsFixtures.RequestId(), account, FreezeBlocks.AllActivity, StatedReason.Of("Test freeze"), AskedBy.Of("local"), CancellationToken.None),
        Is.InstanceOf<PlaceAccountFreezeOutcome.Placed>());

    protected ModuleTransactions Transactions(TimeSpan? lockTimeout = null) => LedgerStore.Transactions(Database.Core, lockTimeout);

    protected static BankCalendar Calendar { get; } = new(FirstBusinessDate.Zone, EodStartTime.Midnight);

    protected BusinessDateTaking Taking => new(Calendar, Clock);

    protected PostingEngine Engine => new(Taking, Clock);

    protected PostingReading Postings => new(LedgerStore.Contexts(Database.Core));

    private AccountPostings AccountPostings(TimeSpan? lockTimeout) => new(Transactions(lockTimeout), Taking, Engine, Postings, NullLogger<AccountPostings>.Instance);

    /// <summary>Credits an account from cash.</summary>
    protected async Task<PostingId> Credit(AccountNumber account, decimal amount, BusinessDate? valueDate = null) => Posted(
        await AccountPostings(null).Credit(LedgerFixtures.PostingReference(), account, NzdOf(amount), Cash, valueDate, null, AskedBy.Of("local"), CancellationToken.None));

    /// <summary>Credits an account in any currency from a GL account.</summary>
    protected async Task Credit(AccountNumber account, Money money, GlAccountNumber from) => Posted(
        await AccountPostings(null).Credit(LedgerFixtures.PostingReference(), account, money, from, null, null, AskedBy.Of("local"), CancellationToken.None));

    /// <summary>Debits an account to cash.</summary>
    protected async Task<PostingId> Debit(AccountNumber account, decimal amount, BusinessDate? valueDate = null) => Posted(await AskForADebit(account, amount, valueDate));

    /// <summary>Asks for a debit of an account to cash, which may be refused.</summary>
    protected Task<AccountPostingOutcome> AskForADebit(AccountNumber account, decimal amount, BusinessDate? valueDate = null) =>
        AccountPostings(null).Debit(LedgerFixtures.PostingReference(), account, NzdOf(amount), Cash, valueDate, null, AskedBy.Of("local"), CancellationToken.None);

    /// <summary>Asks for a credit of 0.01 to an account from cash, which is to be refused.</summary>
    private protected Task<AccountPostingOutcome> AskForACredit(OwnAccount account) => AccountPostings(null).Credit(
        LedgerFixtures.PostingReference(), account.Number, NzdOf(0.01m), Cash, null, null, AskedBy.Of("local"), CancellationToken.None);

    /// <summary>Moves money from one account to another.</summary>
    protected async Task<PostingId> Transfer(AccountNumber from, AccountNumber to, decimal amount, BusinessDate? valueDate = null) => Posted(
        await AccountPostings(null).Transfer(LedgerFixtures.PostingReference(), from, to, NzdOf(amount), valueDate, null, AskedBy.Of("local"), CancellationToken.None));

    /// <summary>Reverses a posting. The reversal counts from the value date of that posting.</summary>
    protected async Task<PostingId> Reverse(PostingId posting) => Posted(
        await new PostingReversing(Transactions(), Taking, Engine, Postings, NullLogger<PostingReversing>.Instance).Reverse(
            LedgerFixtures.PostingReference(), posting, null, AskedBy.Of("local"), CancellationToken.None));

    private static PostingId Posted(AccountPostingOutcome outcome)
    {
        Assert.That(outcome, Is.InstanceOf<AccountPostingOutcome.Posted>());
        return ((AccountPostingOutcome.Posted)outcome).PostingId;
    }

    /// <summary>The use case that starts a close, which waits for the business date lock for as long as the test holds it up.</summary>
    protected BusinessDateClosing ClosingThatWaits => new(Transactions(Patient), Calendar, Clock, NullLogger<BusinessDateClosing>.Instance);

    protected BusinessDateClosing Closing => new(Transactions(), Calendar, Clock, NullLogger<BusinessDateClosing>.Instance);

    /// <summary>Starts the close of the business date: from here on it is closing.</summary>
    protected async Task StartTheClose(BusinessDate date) => Assert.That(await Closing.Start(date, CancellationToken.None), Is.InstanceOf<StartCloseOutcome.Started>());

    /// <summary>Starts the close of the business date, and has its interest paid and accrued: what is left of it is the interest adjustments and the proof.</summary>
    protected async Task CloseAsFarAsTheAdjustments(BusinessDate date)
    {
        await StartTheClose(date);
        Assert.That(await Pay(date), Is.InstanceOf<PayOutcome.Paid>());
        Assert.That(await Accrue(date), Is.InstanceOf<AccrueOutcome.Accrued>());
    }

    /// <summary>Ends the close of the business date: it is closed, and the next one is open.</summary>
    protected async Task EndTheClose(BusinessDate date) => Assert.That(await Closing.Finish(date, CancellationToken.None), Is.InstanceOf<FinishCloseOutcome.Closed>());

    /// <summary>Closes the business dates from the one on which the core stands to the day before this one, each by a run of EOD.</summary>
    protected async Task CloseUpTo(BusinessDate next) =>
        await Database.MoveTheBusinessDateOn(next.ToDateOnly().DayNumber - (await Today()).ToDateOnly().DayNumber, Clock, TaxRule);

    /// <summary>The services of the two hosts by which a business date is closed: what records a close request, and the tick of EOD, as the hosts compose both (PE3 R17).</summary>
    /// <param name="steps">The step list, when it is not that of the hosts as they compose it.</param>
    protected ServiceProvider HostsWithEod(Func<IServiceProvider, EodSteps>? steps = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Core"] = Database.Core, ["Bank:TimeZone"] = "Pacific/Auckland" })
            .Build();
        var services = new ServiceCollection()
            .AddLogging()
            .AddMetrics()
            .AddSingleton<TimeProvider>(Clock)
            .AddLedger(configuration)
            .AddLedgerOperatorUseCases()
            .AddProducts(configuration)
            .AddAccounts(configuration)
            .AddBooksProving()
            .AddInterest(configuration)
            .AddEod(configuration)
            .AddEodWork(configuration);
        return (steps is null ? services : services.AddSingleton(steps)).BuildServiceProvider();
    }

    /// <summary>The business date.</summary>
    protected async Task<BusinessDate> Today() =>
        (await new BusinessDateReading(LedgerStore.Contexts(Database.Core), Calendar, Clock).Picture(CancellationToken.None)).Current!.Date;

    /// <summary>What makes the accruals.</summary>
    /// <param name="page">How many accounts a page has, when it is not the usual number.</param>
    /// <param name="logger">What it logs to, when it is not the log of the test.</param>
    /// <param name="lockTimeout">The lock time-out, when it is not the usual one.</param>
    /// <param name="dayCounts">The day counts of the core, when they are not those of the hosts.</param>
    protected Accruing Accruing(int? page = null, ILogger<Accruing>? logger = null, TimeSpan? lockTimeout = null, DayCounts? dayCounts = null) =>
        new(
            Transactions(lockTimeout),
            InterestStore.Contexts(Database.Core),
            Rates(dayCounts),
            new AccountsWithProductsReading(AccountsStore.Contexts(Database.Core)),
            Engine,
            Meter.Factory,
            logger ?? AccruingLog) { AccountsInAPage = page ?? 500 };

    /// <summary>What makes the interest adjustments. The parameters are those of <see cref="Accruing"/>.</summary>
    protected Adjusting Adjusting(int? page = null, ILogger<Adjusting>? logger = null, TimeSpan? lockTimeout = null, DayCounts? dayCounts = null) =>
        new(
            Transactions(lockTimeout),
            InterestStore.Contexts(Database.Core),
            Rates(dayCounts),
            new AccountsWithProductsReading(AccountsStore.Contexts(Database.Core)),
            BackDated,
            new ManyAccountSumsReading(LedgerStore.Contexts(Database.Core)),
            Engine,
            Meter.Factory,
            logger ?? AdjustingLog) { AccountsInAPage = page ?? 100 };

    protected Task<AdjustOutcome> Adjust(BusinessDate date, int? page = null) => Adjusting(page).Adjust(date, CancellationToken.None, CancellationToken.None);

    private RatesReading Rates(DayCounts? dayCounts = null) => new(ProductsStore.Contexts(Database.Core), dayCounts ?? DayCounts.OfTheNewCore);

    protected Task<AccrueOutcome> Accrue(BusinessDate date, int? page = null) => Accruing(page).Accrue(date, CancellationToken.None, CancellationToken.None);

    /// <summary>What makes the interest payments of a date. The parameters are those of <see cref="Accruing"/>.</summary>
    protected Paying Paying(int? page = null, ILogger<Paying>? logger = null, TimeSpan? lockTimeout = null, DayCounts? dayCounts = null) =>
        new(
            Transactions(lockTimeout),
            InterestStore.Contexts(Database.Core),
            Rates(dayCounts),
            new AccountsWithProductsReading(AccountsStore.Contexts(Database.Core)),
            Assessing,
            BankPostings,
            BackDated,
            Clock,
            Meter.Factory,
            logger ?? PayingLog) { AccountsInAPage = page ?? 500 };

    private BankPostings BankPostings => new(Taking, Engine, Postings);

    private TaxAssessing Assessing => new(new HeldTaxDataReading(InterestStore.Contexts(Database.Core)), TaxRule);

    /// <summary>What makes dormant the accounts of a date. The parameters are those of <see cref="Accruing"/>.</summary>
    protected MakingDormant MakingDormant(int? page = null, ILogger<MakingDormant>? logger = null) =>
        new(
            Transactions(),
            AccountsStore.Contexts(Database.Core),
            new ProductReading(ProductsStore.Contexts(Database.Core)),
            new AccountsWithProductsReading(AccountsStore.Contexts(Database.Core)),
            Clock,
            Meter.Factory,
            logger ?? NullLogger<MakingDormant>.Instance) { AccountsInAPage = page ?? 500 };

    /// <summary>Makes dormant the accounts that are due on a date.</summary>
    protected Task<MakeDormantOutcome> MakeDormant(BusinessDate date) => MakingDormant().MakeDormant(date, CancellationToken.None, CancellationToken.None);

    protected Task<PayOutcome> Pay(BusinessDate date, int? page = null) => Paying(page).Pay(date, CancellationToken.None, CancellationToken.None);

    /// <summary>Asks for an interest payment off the cycle, as the operator ana.</summary>
    protected Task<PayOffCycleOutcome> PayOffCycle(AccountNumber account, TimeSpan? lockTimeout = null) =>
        new PayingOffCycle(
            Transactions(lockTimeout),
            Taking,
            new AccountReading(AccountsStore.Contexts(Database.Core)),
            new ProductReading(ProductsStore.Contexts(Database.Core)),
            new AccountsWithProductsReading(AccountsStore.Contexts(Database.Core)),
            Assessing,
            BankPostings,
            BackDated,
            Clock,
            Meter.Factory,
            OffCycleLog).Pay(account, AskedBy.Of("ana"), CancellationToken.None);

    /// <summary>Asks for the accrued interest of an account to be written off, as the operator ana, who expects 3.00 unless the test says otherwise.</summary>
    protected Task<WriteOffOutcome> WriteOff(AccountNumber account, string reason = "The credit was booked in error", Money? expected = null, TimeSpan? lockTimeout = null) =>
        new WritingOff(
            Transactions(lockTimeout),
            Taking,
            new AccountReading(AccountsStore.Contexts(Database.Core)),
            new ProductReading(ProductsStore.Contexts(Database.Core)),
            Engine,
            BackDated,
            Clock,
            WritingOffLog).WriteOff(account, expected ?? NzdOf(3m), StatedReason.Of(reason), AskedBy.Of("ana"), CancellationToken.None);

    /// <summary>
    /// The second example of PE6, "A credit before an interest payment that was made", as it stands on 2026-12-05 before that date closes: the month of PE2, and a
    /// credit of 1,000.00 with the value date 2026-11-10.
    /// </summary>
    protected async Task<AccountNumber> AccountThatWasCreditedLate()
    {
        var account = await AccountThatHolds(1940.71m);
        await CloseUpTo(Day(10));
        await Debit(account, 808.55m);
        await CloseUpTo(Day(22));
        await Credit(account, 1504.60m);
        await CloseUpTo(Day(25));
        await Debit(account, 305.84m);
        await CloseUpTo(Day(35));
        await Credit(account, 1000m, valueDate: Day(10));
        return account;
    }

    /// <summary>
    /// The fourth example of PE6, "A reversal that takes back interest that was paid", as it stands on 2026-12-04. The account holds the 3.00 that it was paid for
    /// November, and its accrued interest is -2.99910000.
    /// </summary>
    protected async Task<AccountNumber> AccountThatWasPaidTooMuch()
    {
        var account = await AccountThatHolds(0m);
        var credit = await Credit(account, 1000m);
        await CloseUpTo(Day(33));
        await Reverse(credit);
        await CloseUpTo(Day(34));
        Assert.That((await AccruedOf(account), await Kept(account)), Is.EqualTo(("-2.99910000", 3m)));
        return account;
    }

    protected Task<InterestComparison> Compare() => Comparing(Database).Compare(CancellationToken.None);

    /// <summary>What compares the interest of a database, which may be another than that of the test.</summary>
    protected static InterestComparing Comparing(TestDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        var ledger = LedgerStore.Contexts(database.Core);
        return new InterestComparing(
            LedgerStore.Transactions(database.Core),
            new ProductReading(ProductsStore.Contexts(database.Core)),
            new AccountsWithProductsReading(AccountsStore.Contexts(database.Core)),
            new GlAccountBalances(ledger, new ChartReading(ledger), new BusinessDateReading(ledger, Calendar, TimeProvider.System)));
    }

    /// <summary>The account id of an account.</summary>
    protected async Task<AccountId> IdOf(AccountNumber number)
    {
        await using var context = AccountsStore.Contexts(Database.Core).Create();
        return AccountId.Of(await context.Accounts.Where(row => row.AccountNumber == number.Value).Select(row => row.AccountId).SingleAsync());
    }

    /// <summary>The kept balance of an account.</summary>
    protected async Task<decimal> Kept(AccountNumber number) => (await BalanceOf(number)).Kept.Amount;

    protected async Task<AccountState> StateOf(AccountNumber number) => (await BalanceOf(number)).State;

    /// <summary>The date since which an account is unused.</summary>
    protected async Task<BusinessDate> UnusedSinceOf(AccountNumber number) => (await BalanceOf(number)).UnusedSince;

    private async Task<AccountBalance> BalanceOf(AccountNumber number) => (await new AccountReading(AccountsStore.Contexts(Database.Core)).Read(number, CancellationToken.None))!.Balance;

    /// <summary>The accruals of an account, in the order of their dates.</summary>
    protected async Task<IReadOnlyList<AccrualRecord>> AccrualsOf(AccountNumber number)
    {
        var id = (await IdOf(number)).Value;
        await using var context = InterestStore.Contexts(Database.Core).Create();
        return await context.Accruals.AsNoTracking().Where(row => row.AccountId == id).OrderBy(row => row.BusinessDate).ToListAsync();
    }

    /// <summary>The accrual of each of these accounts for each date, in their order, with the adjusted days of that date added to it.</summary>
    private protected async Task<IReadOnlyList<(AccountNumber Account, int Day, string Interest)>> PastDaysOf(IEnumerable<OwnAccount> accounts)
    {
        await using var context = InterestStore.Contexts(Database.Core).Create();
        var accruals = (await context.Accruals.AsNoTracking().ToListAsync()).ToLookup(row => row.AccountId);
        var adjusted = (await context.InterestAdjustmentDays.AsNoTracking().ToListAsync()).ToLookup(row => (row.AccountId, row.AccrualDate), row => row.Amount);
        var all = new List<(AccountNumber Account, int Day, string Interest)>();
        foreach (var account in accounts)
        {
            var id = (await IdOf(account.Number)).Value;
            all.AddRange(
                from row in accruals[id]
                orderby row.BusinessDate
                select (account.Number, row.BusinessDate.ToDateOnly().DayNumber - First.ToDateOnly().DayNumber + 1, adjusted[(id, row.BusinessDate)].Aggregate(row.Amount, (sum, its) => sum + its).ToString()));
        }

        return all;
    }

    /// <summary>The accrual of an account for a business date, as its text, or null when it has none.</summary>
    protected async Task<string?> AccrualOf(AccountNumber number, BusinessDate date) => (await AccrualsOf(number)).SingleOrDefault(row => row.BusinessDate == date)?.Amount.ToString();

    /// <summary>The interest row of an account, or null when it has none.</summary>
    protected async Task<AccruedInterestRecord?> InterestRowOf(AccountNumber number)
    {
        var id = (await IdOf(number)).Value;
        await using var context = InterestStore.Contexts(Database.Core).Create();
        return await context.AccruedInterest.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == id);
    }

    /// <summary>The accrued interest of an account, as its text, or null when it has no interest row.</summary>
    protected async Task<string?> AccruedOf(AccountNumber number) => (await InterestRowOf(number))?.Amount.ToString();

    /// <summary>The interest adjustments of an account, in the order of their dates.</summary>
    protected async Task<IReadOnlyList<InterestAdjustmentRecord>> AdjustmentsOf(AccountNumber number)
    {
        var id = (await IdOf(number)).Value;
        await using var context = InterestStore.Contexts(Database.Core).Create();
        return await context.InterestAdjustments.AsNoTracking().Where(row => row.AccountId == id).OrderBy(row => row.BusinessDate).ToListAsync();
    }

    /// <summary>The days of the interest adjustment of an account for a business date, in their order, each as its date, its two balances, its rate set and its amount.</summary>
    protected async Task<IReadOnlyList<(BusinessDate Day, decimal Before, decimal After, int RateSet, string Amount)>> AdjustedDaysOf(AccountNumber number, BusinessDate date)
    {
        var id = (await IdOf(number)).Value;
        await using var context = InterestStore.Contexts(Database.Core).Create();
        var rows = await context.InterestAdjustmentDays.AsNoTracking().Where(row => row.AccountId == id && row.BusinessDate == date).OrderBy(row => row.AccrualDate).ToListAsync();
        return rows.ConvertAll(row => (row.AccrualDate, row.BalanceBefore.Amount, row.BalanceAfter.Amount, row.RateSetNumber, row.Amount.ToString()));
    }

    /// <summary>The interest payments of an account, in the order of their ids.</summary>
    protected async Task<IReadOnlyList<InterestPaymentRecord>> PaymentsOf(AccountNumber number)
    {
        var id = (await IdOf(number)).Value;
        await using var context = InterestStore.Contexts(Database.Core).Create();
        return await context.InterestPayments.AsNoTracking().Where(row => row.AccountId == id).OrderBy(row => row.InterestPaymentId).ToListAsync();
    }

    /// <summary>The interest payments of an account, each as its date, the accrued interest that it paid and the money.</summary>
    protected async Task<IReadOnlyList<(BusinessDate Date, string Accrued, decimal Amount)>> PaidTo(AccountNumber number) =>
        [.. (await PaymentsOf(number)).Select(row => (row.BusinessDate, row.AccruedInterest.ToString(), row.Amount.Amount))];

    /// <summary>The withholdings of an account, in the order of their interest payments.</summary>
    protected async Task<IReadOnlyList<WithholdingRecord>> WithholdingsOf(AccountNumber number)
    {
        var id = (await IdOf(number)).Value;
        await using var context = InterestStore.Contexts(Database.Core).Create();
        return await context.Withholdings.AsNoTracking().Where(row => row.AccountId == id).OrderBy(row => row.InterestPaymentId).ToListAsync();
    }

    /// <summary>The withholdings of an account, each as the tax data record that it names, the treatment, the rate and the tax.</summary>
    protected async Task<IReadOnlyList<(int? TaxData, string Treatment, decimal? Rate, decimal Tax)>> WithheldFrom(AccountNumber number) =>
        [.. (await WithholdingsOf(number)).Select(row => (row.TaxDataNumber, row.Treatment.Word(), row.Rate, row.Amount.Amount))];

    /// <summary>The read of the tax report.</summary>
    protected TaxReportReading TaxReports => new(
        Transactions(),
        new ChartReading(LedgerStore.Contexts(Database.Core)),
        new BusinessDateReading(LedgerStore.Contexts(Database.Core), Calendar, Clock),
        new ProductReading(ProductsStore.Contexts(Database.Core)),
        new LinesOfAKindReading(LedgerStore.Contexts(Database.Core)));

    /// <summary>The tax report of a month, or of a run of them, in NZD unless another currency is given.</summary>
    protected async Task<TaxReport> ReportOf(string first, string? last = null, Currency? currency = null)
    {
        var report = await TaxReports.Read(currency ?? Nzd, Period(first, last ?? first), CancellationToken.None);
        Assert.That(report, Is.Not.Null, "the core keeps books in the currency");
        return report!;
    }

    /// <summary>The period from one month to another, each as <c>yyyy-MM</c>.</summary>
    protected static TaxPeriod Period(string first, string last)
    {
        static BusinessDate In(string month) => BusinessDate.FromDateOnly(DateOnly.ParseExact($"{month}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture));
        Assert.That(TaxPeriod.TryOf(In(first), In(last), out var period), Is.True);
        return period!;
    }

    /// <summary>The interest write-offs of an account, in the order of their ids.</summary>
    protected async Task<IReadOnlyList<InterestWriteOffRecord>> WriteOffsOf(AccountNumber number)
    {
        var id = (await IdOf(number)).Value;
        await using var context = InterestStore.Contexts(Database.Core).Create();
        return await context.InterestWriteOffs.AsNoTracking().Where(row => row.AccountId == id).OrderBy(row => row.InterestWriteOffId).ToListAsync();
    }

    /// <summary>Posts an amount from one GL account to another, as a movement.</summary>
    protected async Task PostToTheGl(GlAccountNumber debit, GlAccountNumber credit, decimal amount)
    {
        var lines = new[] { PostingLine.Of(debit, Side.Debit, NzdOf(amount)), PostingLine.Of(credit, Side.Credit, NzdOf(amount)) };
        var asked = new PostingAsked(LedgerFixtures.PostingReference(), PostingKind.Movement, null, AskedBy.Of("local"), null, lines);
        var run = await Transactions().RecordOnce((transaction, token) => Engine.Post(transaction, asked, token), CancellationToken.None);
        Assert.That(((UseCaseOutcome<PostingOutcome>.Done)run).Value, Is.InstanceOf<PostingOutcome.Posted>());
    }

    /// <summary>The balance of a GL account as the books stand.</summary>
    protected async Task<decimal> BalanceOf(GlAccountNumber account)
    {
        var ledger = LedgerStore.Contexts(Database.Core);
        var answer = await new GlAccountBalances(ledger, new ChartReading(ledger), new BusinessDateReading(ledger, Calendar, Clock)).AsTheBooksStand(account, CancellationToken.None);
        return ((GlAccountBalanceAnswer.Found)answer).Balance.Amount;
    }

    /// <summary>The postings of a kind, in the order of their ids.</summary>
    protected async Task<IReadOnlyList<Posting>> PostingsOf(PostingKind kind)
    {
        await using var context = LedgerStore.Contexts(Database.Core).Create();
        var ids = await context.Postings.AsNoTracking().Where(row => row.PostingKind == kind).OrderBy(row => row.PostingId).Select(row => row.PostingId).ToListAsync();
        var postings = new List<Posting>();
        foreach (var id in ids)
        {
            postings.Add((await Postings.Read(PostingId.Of(id), CancellationToken.None))!);
        }

        return postings;
    }

    /// <summary>Has the database refuse every row of a table that is not like this, from now on, whatever its rows are: work that writes one is cut off there.</summary>
    protected Task CutOff(string table, string everyRowIs) => AsTheOwner($"ALTER TABLE core.{table} WITH NOCHECK ADD CONSTRAINT CK_{table}_OfTheTest CHECK ({everyRowIs})");

    /// <summary>Takes back what <see cref="CutOff"/> did.</summary>
    protected Task CutOffNoMore(string table) => AsTheOwner($"ALTER TABLE core.{table} DROP CONSTRAINT CK_{table}_OfTheTest");

    /// <summary>Sends a statement as the owner login, which may write what the code may not.</summary>
    protected async Task AsTheOwner(string statement) => Assert.That(await ErrorOf(Database.Owner, statement), Is.Null, statement);
}
