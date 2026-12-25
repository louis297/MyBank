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
    /// <param name="clock">The system time. None is the real one.</param>
    /// <param name="code">Its code, on a database of the test's own. None is one that no other test has.</param>
    public static async Task<ProductCode> OpenProduct(
        this TestDatabase database,
        Currency currency,
        GlAccountNumber? under = null,
        DayCountWord? dayCount = null,
        Tiers? tiers = null,
        TimeProvider? clock = null,
        ProductCode? code = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        var time = clock ?? TimeProvider.System;
        code ??= ProductCode();
        var content = ProductContent.Of(
            Something,
            currency,
            under ?? await database.OpenGlAccount(GlAccountType.Liability, currency, hasSubledger: true, clock),
            paysInterest: dayCount is not null || tiers is not null,
            dayCount,
            tiers);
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
}
