using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.TakingOn;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Primitives;

namespace MyBank.Testing;

/// <summary>
/// What Testing gives a test of what the core takes on (MG3 R33). Everything is done by the use cases, as the module login. The numbers are the test's own, and the
/// day as at is held to the business date, so a test that takes anything on has a fresh database.
/// </summary>
public static class TakingOnFixtures
{
    /// <summary>The batch of whatever a test does not say one of.</summary>
    public static readonly BatchNumber Batch = BatchNumber.Of(1);

    private static readonly BankCalendar Calendar = new(FirstBusinessDate.Zone, EodStartTime.Midnight);
    private static readonly AskedBy Fixture = AskedBy.Of(FirstBusinessDate.SetBy);
    private static readonly NewZealandAccountNumberRule KeptElsewhere = new("99", "0001", 0, 49_999);
    private static readonly CustomerContent Someone = new(CustomerKind.Person, CustomerName.Of("Customer that was taken on"));

    /// <summary>An account number of the bank that the core does not issue: the one at this place, from 0, of a rule with the serials below the core's.</summary>
    public static AccountNumber NumberKeptElsewhere(int place) =>
        Enumerable.Range(0, 50_000).Select(KeptElsewhere.Issue).OfType<IssuedAccountNumber.Issued>().ElementAt(place).Number;

    /// <summary>The number of the migration transit account of a currency, as the chart of a core that is loaded has it (MG3 R36).</summary>
    public static GlAccountNumber MigrationTransit(Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return GlAccountNumber.Of($"1090-{currency.Code}");
    }

    /// <summary>Opens the migration transit account of a currency, an asset with no subledger, and gives its number.</summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="currency">The currency, a ledger currency of the test database.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static Task<GlAccountNumber> OpenMigrationTransit(this TestDatabase database, Currency currency, TimeProvider? clock = null) =>
        database.OpenGlAccount(GlAccountType.Asset, currency, clock: clock, @as: MigrationTransit(currency));

    /// <summary>
    /// Takes a customer on, and gives its number. It has tax data that says it is exempt, as a customer that the fixture opens does (PE2 R36).
    /// </summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="number">The customer number that it had, which is none that the core issues.</param>
    /// <param name="content">Its kind and its name. None is a person of the fixture's.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static async Task<CustomerNumber> TakeOnCustomer(this TestDatabase database, string number, CustomerContent? content = null, TimeProvider? clock = null)
    {
        var customer = CustomerNumber.Of(number);
        return await database.TakeOnCustomers([new CustomerToTakeOn(customer, content ?? Someone)], clock) is TakeCustomersOnOutcome.Answered { Answers: [CustomerTakingOnAnswer.TakenOn] }
            ? customer
            : throw new InvalidOperationException($"The customer {customer} was not taken on.");
    }

    /// <summary>Asks for a page of customers to be taken on, and gives what the use case gave. Each that is taken on has tax data that says it is exempt.</summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="page">The customers.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static async Task<TakeCustomersOnOutcome> TakeOnCustomers(this TestDatabase database, IReadOnlyList<CustomerToTakeOn> page, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(page);
        var time = clock ?? TimeProvider.System;
        var takingOn = new CustomersTakingOn(
            LedgerStore.Transactions(database.Core), new BusinessDateTaking(Calendar, time), time, NullLogger<CustomersTakingOn>.Instance);
        var outcome = await takingOn.TakeOn(Batch, page, Fixture, CancellationToken.None);
        if (outcome is TakeCustomersOnOutcome.Answered { Answers: var answers })
        {
            foreach (var (customer, _) in page.Zip(answers).Where(its => its.Second is CustomerTakingOnAnswer.TakenOn))
            {
                await database.SayExempt(customer.Number, clock);
            }
        }

        return outcome;
    }

    /// <summary>
    /// Takes an account on with its opening accrued interest, as at the day before the business date, and gives its number. It opens the migration transit account of
    /// the currency when the test database has none.
    /// </summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="account">The account, under a number that the core does not issue.</param>
    /// <param name="openingAccruedInterest">What it had earned and had not been paid, in the currency of its balance.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static async Task<AccountNumber> TakeOnAccount(this TestDatabase database, AccountToTakeOn account, decimal openingAccruedInterest = 0m, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(account);
        var brought = new AccountWithInterest(account, UnroundedAmount.FromCalculation(openingAccruedInterest, account.Balance.Currency));
        return await database.TakeOnAccounts([brought], clock) is TakeAccountsOnOutcome.Answered { Answers: [TakeAccountOnAnswer.TakenOn] }
            ? account.Number
            : throw new InvalidOperationException($"The account {account.Number} was not taken on.");
    }

    /// <summary>Asks for a page of accounts to be taken on, as at the day before the business date, and gives what the use case gave.</summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="page">The accounts.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static async Task<TakeAccountsOnOutcome> TakeOnAccounts(this TestDatabase database, IReadOnlyList<AccountWithInterest> page, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(page);
        var (time, ledger) = (clock ?? TimeProvider.System, LedgerStore.Contexts(database.Core));
        var (taking, chart, products) = (new BusinessDateTaking(Calendar, time), new ChartReading(ledger), new ProductReading(ProductsStore.Contexts(database.Core)));
        var engine = new PostingEngine(taking, time);
        var transit = new List<MigrationTransitAccount>();
        foreach (var currency in page.Select(its => its.Account.Balance.Currency).Distinct())
        {
            var number = MigrationTransit(currency);
            transit.Add(new MigrationTransitAccount(currency, await chart.Read(number, CancellationToken.None) is null ? await database.OpenMigrationTransit(currency, clock) : number));
        }

        var takingOn = new TakingOnAccounts(
            LedgerStore.Transactions(database.Core),
            taking,
            products,
            new AccountsTakingOn(taking, engine, new PostingReading(ledger), chart, products, NewZealandAccountNumberRule.OfTheNewCore, time),
            engine,
            NullLogger<TakingOnAccounts>.Instance);
        return await takingOn.TakeOn(Batch, (await Today(database, time)).AddDays(-1), transit, page, Fixture, CancellationToken.None);
    }

    /// <summary>Asks for the opening posting of a GL account, as at the day before the business date, and gives what the use case gave.</summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="glAccount">The GL account.</param>
    /// <param name="balance">What it brings. The migration transit account of its currency is the other side.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static async Task<GlOpeningPostingOutcome> BringBalance(this TestDatabase database, GlAccountNumber glAccount, Money balance, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(balance);
        var time = clock ?? TimeProvider.System;
        var taking = new BusinessDateTaking(Calendar, time);
        var postings = new GlOpeningPostings(LedgerStore.Transactions(database.Core), taking, new PostingEngine(taking, time), NullLogger<GlOpeningPostings>.Instance);
        return await postings.Post(Batch, (await Today(database, time)).AddDays(-1), glAccount, balance, MigrationTransit(balance.Currency), Fixture, CancellationToken.None);
    }

    /// <summary>The business date.</summary>
    internal static async Task<BusinessDate> Today(TestDatabase database, TimeProvider time) =>
        (await new BusinessDateReading(LedgerStore.Contexts(database.Core), Calendar, time).Picture(CancellationToken.None)).Current!.Date;
}
