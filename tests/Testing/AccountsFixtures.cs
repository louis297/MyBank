using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Openings;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Primitives;
using ProductCode = MyBank.Core.Products.Domain.ProductCode;
using RequestId = MyBank.Core.Accounts.Domain.RequestId;

namespace MyBank.Testing;

/// <summary>
/// What Testing gives a test of customers and accounts (CL2 R18, CL7 R23, PE1 R23): request ids that no other test has, and customers and accounts
/// of the test's own, with money or with none. Everything is done by the use cases of Core.Accounts, as the module login: no fixture writes a row itself. On the shared
/// test database the numbers depend on what other tests opened, so a test there asserts none.
/// </summary>
public static class AccountsFixtures
{
    private static readonly BankCalendar Calendar = new(FirstBusinessDate.Zone, EodStartTime.Midnight);
    private static readonly AskedBy Fixture = AskedBy.Of(FirstBusinessDate.SetBy);
    private static readonly NewZealandTaxRule TheTaxRule = new();
    private static readonly TaxData Exempt = new(TheTaxRule.Read("49091850"), ChosenRate: null, Exempt: true);
    private static readonly CustomerContent Someone = new(CustomerKind.Person, CustomerName.Of("Customer of a test"));

    /// <summary>A request id that no other test has.</summary>
    public static RequestId RequestId() => Core.Accounts.Domain.RequestId.Of($"T-{Convert.ToHexString(RandomNumberGenerator.GetBytes(8))}");

    /// <summary>
    /// Opens a customer of the test's own, and gives its number. The customer has tax data from the business date on: a tax number, no chosen rate, and exempt
    /// (PE4 R28). So an account of it is paid its interest whole, with a withholding of zero.
    /// </summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="content">Its kind and its name. None is a person of the fixture's.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static async Task<CustomerNumber> OpenCustomer(this TestDatabase database, CustomerContent? content = null, TimeProvider? clock = null)
    {
        var customer = await database.OpenCustomerWithNoTaxData(content, clock);
        await database.SayExempt(customer, clock);
        return customer;
    }

    /// <summary>Sets tax data for a customer from the business date on: a tax number, no chosen rate, and exempt.</summary>
    internal static async Task SayExempt(this TestDatabase database, CustomerNumber customer, TimeProvider? clock)
    {
        var time = clock ?? TimeProvider.System;
        var today = (await new BusinessDateReading(LedgerStore.Contexts(database.Core), Calendar, time).Picture(CancellationToken.None)).Current!.Date;
        var setting = new TaxDataSetting(
            LedgerStore.Transactions(database.Core),
            new BusinessDateTaking(Calendar, time),
            new CustomersReading(AccountsStore.Contexts(database.Core)),
            TheTaxRule,
            time,
            NullLogger<TaxDataSetting>.Instance);
        var outcome = await setting.Set(TaxDataRequestId.Of(RequestId().Value), new TaxDataChange(customer, today, Exempt), Fixture, CancellationToken.None);
        if (outcome is not SetTaxDataOutcome.Set)
        {
            throw new InvalidOperationException($"The tax data of the customer {customer} was not set: {outcome}.");
        }
    }

    /// <summary>Opens a customer of the test's own that has given the bank nothing for the tax office, and gives its number (PE4 R28).</summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="content">Its kind and its name. None is a person of the fixture's.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static async Task<CustomerNumber> OpenCustomerWithNoTaxData(this TestDatabase database, CustomerContent? content = null, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        var time = clock ?? TimeProvider.System;
        var opening = new CustomerOpening(LedgerStore.Transactions(database.Core), new BusinessDateTaking(Calendar, time), time, NullLogger<CustomerOpening>.Instance);
        var outcome = await opening.Open(RequestId(), content ?? Someone, Fixture, CancellationToken.None);
        return outcome is OpenCustomerOutcome.Opened opened ? opened.Number : throw new InvalidOperationException($"The customer was not opened: {outcome}.");
    }

    /// <summary>
    /// Opens an account of the test's own under a product that the fixture opens for it, which pays no interest (PE1 R23), and gives its number.
    /// </summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="currency">Its currency, a ledger currency of the test database.</param>
    /// <param name="customer">Its customer. None is a customer that the fixture opens.</param>
    /// <param name="under">The GL account that it stands under. None is a liability with a subledger that the fixture opens in the currency.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static async Task<AccountNumber> OpenAccount(
        this TestDatabase database, Currency currency, CustomerNumber? customer = null, GlAccountNumber? under = null, TimeProvider? clock = null) =>
        await database.OpenAccount(await database.OpenProduct(currency, under, clock: clock), customer, clock);

    /// <summary>Opens an account of the test's own under a product, with the account number rule as the hosts compose it, and gives its number.</summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="product">The product that it runs under, which gives it its currency and its GL account.</param>
    /// <param name="customer">Its customer. None is a customer that the fixture opens.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static async Task<AccountNumber> OpenAccount(this TestDatabase database, ProductCode product, CustomerNumber? customer = null, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        var time = clock ?? TimeProvider.System;
        var content = new AccountContent(customer ?? await database.OpenCustomer(clock: clock), product);
        var opening = new AccountOpening(
            LedgerStore.Transactions(database.Core),
            new BusinessDateTaking(Calendar, time),
            new ProductReading(ProductsStore.Contexts(database.Core)),
            NewZealandAccountNumberRule.OfTheNewCore,
            time,
            NullLogger<AccountOpening>.Instance);
        var outcome = await opening.Open(RequestId(), content, Fixture, CancellationToken.None);
        return outcome is OpenAccountOutcome.Opened opened ? opened.Number : throw new InvalidOperationException($"The account was not opened: {outcome}.");
    }

    /// <summary>
    /// Opens an account of the test's own that holds money, and gives its number (CL7 R23). The money is credited to it by the use case,
    /// so it has one line.
    /// </summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="money">What it holds, above zero, in a ledger currency of the test database. The account is in that currency.</param>
    /// <param name="customer">Its customer. None is a customer that the fixture opens.</param>
    /// <param name="under">The GL account that it stands under, by a product that the fixture opens. None is a liability with a subledger that the fixture opens in the currency.</param>
    /// <param name="from">The other side of the credit, a GL account with no subledger. None is an asset that the fixture opens in the currency.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static async Task<AccountNumber> OpenAccountWith(
        this TestDatabase database, Money money, CustomerNumber? customer = null, GlAccountNumber? under = null, GlAccountNumber? from = null, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(money);
        return await database.Credited(await database.OpenAccount(money.Currency, customer, under, clock), money, from, clock);
    }

    /// <summary>Opens an account of the test's own under a product that holds money, and gives its number: under a product that pays interest it earns interest (PE2 R36).</summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="money">What it holds, above zero, in the currency of the product.</param>
    /// <param name="product">The product that it runs under.</param>
    /// <param name="from">The other side of the credit, a GL account with no subledger. None is an asset that the fixture opens in the currency.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static async Task<AccountNumber> OpenAccountWith(this TestDatabase database, Money money, ProductCode product, GlAccountNumber? from = null, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(money);
        return await database.Credited(await database.OpenAccount(product, clock: clock), money, from, clock);
    }

    private static async Task<AccountNumber> Credited(this TestDatabase database, AccountNumber number, Money money, GlAccountNumber? from, TimeProvider? clock)
    {
        var time = clock ?? TimeProvider.System;
        var taking = new BusinessDateTaking(Calendar, time);
        var postings = new AccountPostings(
            LedgerStore.Transactions(database.Core),
            taking,
            new PostingEngine(taking, time),
            new PostingReading(LedgerStore.Contexts(database.Core)),
            NullLogger<AccountPostings>.Instance);
        var otherSide = from ?? await database.OpenGlAccount(GlAccountType.Asset, money.Currency, clock: clock);
        var outcome = await postings.Credit(LedgerFixtures.PostingReference(), number, money, otherSide, valueDate: null, narrative: null, Fixture, CancellationToken.None);
        return outcome is AccountPostingOutcome.Posted ? number : throw new InvalidOperationException($"The account {number} was not credited: {outcome}.");
    }
}
