using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Openings;
using MyBank.Primitives;

namespace MyBank.Testing;

/// <summary>
/// What Testing gives a test of products, or of accounts under them (PE1 R23): product codes that no other test has, and products of the test's
/// own. Everything is done by the use case of Core.Products, as the module login: no fixture writes a row itself. On the shared test database
/// the products of other tests are there too, so a test that reads every product looks only at its own.
/// </summary>
public static class ProductsFixtures
{
    private static readonly BankCalendar Calendar = new(FirstBusinessDate.Zone, EodStartTime.Midnight);
    private static readonly AskedBy Fixture = AskedBy.Of(FirstBusinessDate.SetBy);
    private static readonly ProductName Something = ProductName.Of("Product of a test");

    /// <summary>A product code that no other test has.</summary>
    public static ProductCode ProductCode() => Core.Products.Domain.ProductCode.Of($"T-{Convert.ToHexString(RandomNumberGenerator.GetBytes(8))}");

    /// <summary>
    /// Opens a product of the test's own, with the day counts as the hosts compose them, and gives its code. It pays no interest, unless the test
    /// gives a day count and tiers.
    /// </summary>
    /// <param name="database">The test database, which takes business.</param>
    /// <param name="currency">Its currency, a ledger currency of the test database.</param>
    /// <param name="under">The GL account that its accounts stand under. None is a liability with a subledger that the fixture opens in the currency.</param>
    /// <param name="dayCount">The word of its day count, when it is to pay interest.</param>
    /// <param name="tiers">The tiers of its first rate set, when it is to pay interest.</param>
    /// <param name="interestGlAccounts">The GL accounts of its interest, when it is to pay interest. None are two that the fixture opens in the currency (PE2 R36).</param>
    /// <param name="clock">The system time. None is the real one.</param>
    /// <param name="taxPayable">The GL account of its tax payable, when it is to pay interest. None is one that the fixture opens in the currency (PE4 R28).</param>
    /// <param name="dormancyPeriod">Its dormancy period. None is a product that sets none (PE5 R20).</param>
    /// <param name="as">Its code. None is one that no other test has.</param>
    public static async Task<ProductCode> OpenProduct(
        this TestDatabase database,
        Currency currency,
        GlAccountNumber? under = null,
        DayCountWord? dayCount = null,
        Tiers? tiers = null,
        TimeProvider? clock = null,
        InterestGlAccounts? interestGlAccounts = null,
        GlAccountNumber? taxPayable = null,
        DormancyPeriod? dormancyPeriod = null,
        ProductCode? @as = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        var time = clock ?? TimeProvider.System;
        var code = @as ?? ProductCode();
        var paysInterest = dayCount is not null || tiers is not null;
        var content = ProductContent.Of(
            Something,
            currency,
            under ?? await database.OpenGlAccount(GlAccountType.Liability, currency, hasSubledger: true, clock),
            paysInterest,
            dayCount,
            tiers,
            paysInterest ? interestGlAccounts ?? await database.OpenInterestGlAccounts(currency, clock) : null,
            paysInterest ? taxPayable ?? await database.OpenTaxPayable(currency, clock) : null,
            dormancyPeriod);
        var opening = new ProductOpening(
            LedgerStore.Transactions(database.Core),
            new BusinessDateTaking(Calendar, time),
            DayCounts.OfTheNewCore,
            new ChartReading(LedgerStore.Contexts(database.Core)),
            time,
            NullLogger<ProductOpening>.Instance);
        return await opening.Open(code, content, Fixture, CancellationToken.None) is var outcome and not OpenProductOutcome.Opened
            ? throw new InvalidOperationException($"The product {code} was not opened: {outcome}.")
            : code;
    }

    /// <summary>Opens two GL accounts of the test's own for the interest of a product: an expense and a liability, both with no subledger (PE2 R36).</summary>
    public static async Task<InterestGlAccounts> OpenInterestGlAccounts(this TestDatabase database, Currency currency, TimeProvider? clock = null) => new(
        await database.OpenGlAccount(GlAccountType.Expense, currency, clock: clock),
        await database.OpenGlAccount(GlAccountType.Liability, currency, clock: clock));

    /// <summary>Opens a GL account of the test's own for the tax on the interest of a product: a liability with no subledger (PE4 R28).</summary>
    public static Task<GlAccountNumber> OpenTaxPayable(this TestDatabase database, Currency currency, TimeProvider? clock = null) =>
        database.OpenGlAccount(GlAccountType.Liability, currency, clock: clock);
}
