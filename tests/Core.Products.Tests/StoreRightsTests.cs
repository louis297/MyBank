using Microsoft.EntityFrameworkCore;
using MyBank.Core.Products.Store;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Products.Tests;

/// <summary>
/// PE1 R2 to R5, PE2 R5 and R6, PE4 R1 and R2, and PE5 R1 and R2: what the database keeps of products, rate sets and tiers, whatever the code does. Each test is connected as the module
/// login and writes its rows itself, in a database of its own.
/// </summary>
public sealed class StoreRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const int IndexBroken = 2601;
    private const string At = "'2027-03-01T02:00:00+00:00'";

    private static readonly Currency Nzd = Currency.FromCode("NZD");

    private TestDatabase? _made;

    private TestDatabase Database => _made ?? throw new InvalidOperationException("The test made no database.");

    [SetUp]
    public async Task AFreshDatabaseWithAChart()
    {
        _made = await TestRun.FreshDatabase();
        foreach (var currency in new[] { "NZD", "USD" })
        {
            await Succeeds($"INSERT INTO core.LedgerCurrency (Currency, KeptOn, KeptBy, KeptAt) VALUES ('{currency}', '2027-03-01', N'local', {At})");
            await Succeeds(GlAccount($"2010-{currency}", "liability", currency, hasSubledger: true));
        }

        await Succeeds(GlAccount("2020-NZD", "liability", "NZD", hasSubledger: true));
        await Succeeds(GlAccount("2090-NZD", "liability", "NZD", hasSubledger: false));
        await Succeeds(GlAccount("5010-NZD", "expense", "NZD", hasSubledger: false));
        await Succeeds(GlAccount("5010-USD", "expense", "USD", hasSubledger: false));
        await Succeeds(GlAccount("1010-NZD", "asset", "NZD", hasSubledger: false));
    }

    [TearDown]
    public async Task LetTheDatabaseGo()
    {
        if (_made is not null)
        {
            await _made.DisposeAsync();
        }
    }

    [Test]
    public async Task The_model_writes_a_product_a_rate_set_and_its_tiers_and_reads_them_back()
    {
        var date = BusinessDate.Of(2027, 3, 1);
        var at = new DateTimeOffset(2027, 3, 1, 2, 0, 0, TimeSpan.Zero);
        await using (var context = ProductsStore.Contexts(Database.Core).Create())
        {
            context.Add(Tier(2, 10000.00m, 3.65m));
            context.Add(Tier(1, 0m, 1.825m));
            context.Add(new RateSetRecord { ProductCode = "SNZD", RateSetNumber = 1, Currency = Nzd, HoldsFrom = date, SetOn = date, SetBy = "local", SetAt = at });
            context.Add(new ProductRecord
            {
                ProductCode = "SNZD", Name = "Savings account (NZD)", Currency = Nzd, GlAccountNumber = "2010-NZD", PaysInterest = true, DayCount = "actual365", OpenedOn = date,
                OpenedBy = "local", OpenedAt = at,
            });
            await context.SaveChangesAsync();
        }

        Assert.That(
            await Scalar(
                Database.Core,
                "SELECT CONCAT(ProductCode, ' ', Name COLLATE Latin1_General_100_BIN2, ' ', Currency, ' ', GlAccountNumber, ' ', HasSubledger, ' ', PaysInterest, ' ', DayCount, ' ', OpenedOn, ' ', OpenedBy) FROM core.Product"),
            Is.EqualTo("SNZD Savings account (NZD) NZD 2010-NZD 1 1 actual365 2027-03-01 local"));
        Assert.That(
            await Scalar(
                Database.Core,
                "SELECT CONCAT(ProductCode, ' ', RateSetNumber, ' ', Currency, ' ', PaysInterest, ' ', HoldsFrom, ' ', SetOn, ' ', SetBy, ' ', COALESCE(RequestId, N'none')) FROM core.RateSet"),
            Is.EqualTo("SNZD 1 NZD 1 2027-03-01 2027-03-01 local none"));
        Assert.That(
            await Scalar(
                Database.Core,
                "SELECT STRING_AGG(CONCAT(RateSetNumber, ' ', Place, ' ', Currency, ' ', FromAmount, ' ', AnnualRate), ', ') WITHIN GROUP (ORDER BY Place) FROM core.RateTier"),
            Is.EqualTo("1 1 NZD 0.0000 1.8250, 1 2 NZD 10000.0000 3.6500"));

        await using var again = ProductsStore.Contexts(Database.Core).Create();
        var product = await again.Products.SingleAsync(row => row.DayCount == "actual365");
        var rateSet = await again.RateSets.SingleAsync(row => row.HoldsFrom == date);
        var tiers = await again.RateTiers.OrderBy(row => row.Place).ToListAsync();
        Assert.That((product.Name, product.Currency, product.HasSubledger, product.OpenedAt), Is.EqualTo(("Savings account (NZD)", Nzd, true, at)));
        Assert.That((rateSet.RateSetNumber, rateSet.PaysInterest, rateSet.SetAt, rateSet.RequestId), Is.EqualTo((1, true, at, (string?)null)));
        Assert.That(tiers.Select(tier => (tier.FromAmount, tier.AnnualRate)), Is.EqualTo(new[] { (Money.Of(0m, Nzd), 1.825m), (Money.Of(10000m, Nzd), 3.65m) }));

        static RateTierRecord Tier(int place, decimal from, decimal rate) =>
            new() { ProductCode = "SNZD", RateSetNumber = 1, Place = place, Currency = Nzd, FromAmount = Money.Of(from, Nzd), AnnualRate = rate };
    }

    [Test]
    public async Task What_a_product_does_not_take()
    {
        await TheProducts();

        await IsRefused(Product("SNZD"), KeyBroken, "a second product with one code");
        await IsRefused(Product("P-1", currency: "USD"), ConstraintBroken, "a product in USD under deposits in NZD");
        await IsRefused(Product("P-1", glAccount: "1010-NZD"), ConstraintBroken, "a product under cash, which says that there is a subledger");
        await IsRefused(Product("P-1", glAccount: "1010-NZD", hasSubledger: false), ConstraintBroken, "a product under cash, which says that there is none");
        await IsRefused(Product("P-1", glAccount: "2090-NZD"), ConstraintBroken, "a product under the liability with no subledger");
        await IsRefused(Product("P-1", glAccount: "9999-NZD"), ConstraintBroken, "a product under a GL account that the chart does not have");
        await IsRefused(Product("P-1", dayCount: null), ConstraintBroken, "a product that pays interest with no day count");
        await IsRefused(Product("P-1", dayCount: string.Empty), ConstraintBroken, "a product that pays interest with an empty day count");
        await IsRefused(Product("P-1", paysInterest: false), ConstraintBroken, "a product that pays none with a day count");
        await IsRefused(Product(string.Empty), ConstraintBroken, "an empty code");
        await IsRefused(Product("P-1", name: string.Empty), ConstraintBroken, "an empty name");
        await IsRefused(Product("P-1", openedBy: string.Empty), ConstraintBroken, "a product that nobody opened");
    }

    /// <summary>PE2 R6. That the interest expense is an expense, and the interest payable a liability, code keeps and not the database.</summary>
    [Test]
    public async Task The_GL_accounts_of_interest_of_a_product_and_what_they_cannot_be()
    {
        await Succeeds(Interest("SNZD", "5010-NZD", "2090-NZD"));
        await Succeeds(Interest("TNZD", "5010-NZD", "2090-NZD"), "two products with the same two");
        await Succeeds(Interest("CNZD", null, null, null, paysInterest: false), "a product that pays none, with neither");
        await Succeeds(Interest("ONZD", null, null, null), "a product that pays interest, with neither, as one that was opened before there was interest");

        await IsRefused(Interest("P-1", "5010-USD", "2090-NZD"), ConstraintBroken, "an interest expense in another currency");
        await IsRefused(Interest("P-1", "5010-NZD", "9999-NZD"), ConstraintBroken, "an interest payable that the chart does not have");
        await IsRefused(Interest("P-1", "2010-NZD", "2090-NZD"), ConstraintBroken, "an interest expense that has a subledger");
        await IsRefused(Interest("P-1", "2010-NZD", "2020-NZD", hasSubledger: true), ConstraintBroken, "two that say that they have a subledger");
        await IsRefused(Interest("P-1", "5010-NZD", null), ConstraintBroken, "an interest expense alone");
        await IsRefused(Interest("P-1", null, "2090-NZD"), ConstraintBroken, "an interest payable alone");
        await IsRefused(Interest("P-1", "5010-NZD", "2090-NZD", null), ConstraintBroken, "both, and no answer about a subledger");
        await IsRefused(Interest("P-1", "5010-NZD", "2090-NZD", paysInterest: false), ConstraintBroken, "a product that pays none, with both");
        await IsRefused(Interest("P-1", "5010-NZD", "5010-NZD"), ConstraintBroken, "one GL account as both");
        await IsRefused(
            "UPDATE core.Product SET InterestExpenseGlAccountNumber = N'5010-NZD', InterestPayableGlAccountNumber = N'2090-NZD', InterestHasSubledger = 0 WHERE ProductCode = N'ONZD'",
            PermissionDenied,
            "GL accounts of interest for a product that was opened without them");
    }

    /// <summary>PE4 R2. That the tax payable is a liability, and that a product which is opened from now on names one, code keeps and not the database.</summary>
    [Test]
    public async Task The_tax_payable_of_a_product_and_what_it_cannot_be()
    {
        await Succeeds(GlAccount("2030-NZD", "liability", "NZD", hasSubledger: false));
        await Succeeds(GlAccount("2030-USD", "liability", "USD", hasSubledger: false));

        await Succeeds(Tax("SNZD", "2030-NZD"));
        await Succeeds(Tax("TNZD", "2030-NZD"), "two products with the same one");
        await Succeeds(Tax("PNZD", null), "a product that pays interest with none, as one that was opened before tax was withheld");
        await Succeeds(Tax("CNZD", null, null, null, null, paysInterest: false), "a product that pays none, with none");

        await IsRefused(Tax("P-1", "2030-USD"), ConstraintBroken, "a tax payable in another currency");
        await IsRefused(Tax("P-1", "9999-NZD"), ConstraintBroken, "a tax payable that the chart does not have");
        await IsRefused(Tax("P-1", "2010-NZD"), ConstraintBroken, "a tax payable that has a subledger");
        await IsRefused(Tax("P-1", "2030-NZD", null, null, null, paysInterest: false), ConstraintBroken, "a product that pays none, with one");
        await IsRefused(Tax("P-1", "2030-NZD", null, null, null), ConstraintBroken, "a product with no GL accounts of interest, with one");
        await IsRefused(Tax("P-1", "2090-NZD"), ConstraintBroken, "the interest payable as the tax payable");
        await IsRefused(Tax("P-1", "5010-NZD"), ConstraintBroken, "the interest expense as the tax payable");
        await IsRefused("UPDATE core.Product SET TaxPayableGlAccountNumber = N'2030-NZD' WHERE ProductCode = N'PNZD'", PermissionDenied, "a tax payable for a product that was opened without one");
    }

    [Test]
    public async Task The_dormancy_period_of_a_product_and_what_it_cannot_be()
    {
        await Succeeds(Dormancy("SNZD", "365"));
        await Succeeds(Dormancy("P-1", "1"), "the shortest");
        await Succeeds(Dormancy("P-2", "9999"), "the longest");
        await Succeeds(Dormancy("CNZD", "NULL"), "a product that sets none");

        await IsRefused(Dormancy("P-3", "0"), ConstraintBroken, "a period of 0");
        await IsRefused(Dormancy("P-3", "-1"), ConstraintBroken, "a period of -1");
        await IsRefused(Dormancy("P-3", "10000"), ConstraintBroken, "a period of 10,000");
        await IsRefused("UPDATE core.Product SET DormancyPeriodDays = 365 WHERE ProductCode = N'CNZD'", PermissionDenied, "a period for a product that was opened with none");
    }

    [Test]
    public async Task The_rate_sets_of_a_product_and_what_a_rate_set_does_not_take()
    {
        await TheProducts();
        await Succeeds(RateSet("SNZD", 1));
        await Succeeds(RateSet("SNZD", 2, holdsFrom: "2027-04-01", requestId: "change-2"));
        await Succeeds(RateSet("SNZD", 3, holdsFrom: "2027-04-01", requestId: "change-3"));
        await Succeeds(RateSet("SNZD", 4, holdsFrom: "2027-03-20", requestId: "change-4"));

        await IsRefused(RateSet("SUSD", 1, "USD", requestId: "change-5"), ConstraintBroken, "a first rate set with a request id");
        await IsRefused(RateSet("SUSD", 1, "USD", holdsFrom: "2027-03-02"), ConstraintBroken, "a first rate set that holds from another date than the one it was set on");
        await IsRefused(RateSet("SUSD", 0, "USD"), ConstraintBroken, "a number of 0");
        await IsRefused(RateSet("CNZD", 1), ConstraintBroken, "a rate set of the product that pays none, which says that it pays interest");
        await IsRefused(RateSet("CNZD", 1, paysInterest: false), ConstraintBroken, "a rate set of the product that pays none, which says that it pays none");
        await IsRefused(RateSet("SNZD", 5, "USD", "2027-05-01", "change-5"), ConstraintBroken, "a rate set in USD of a product in NZD");
        await IsRefused(RateSet("XNZD", 1), ConstraintBroken, "a rate set of a product code that no product has");
        await IsRefused(RateSet("SNZD", 5, holdsFrom: "2027-05-01"), ConstraintBroken, "a later rate set with no request id");
        await IsRefused(RateSet("SNZD", 5, holdsFrom: "2027-05-01", requestId: string.Empty), ConstraintBroken, "a later rate set with an empty request id");
        await IsRefused(RateSet("SNZD", 5, holdsFrom: "2027-03-01", requestId: "change-5"), ConstraintBroken, "a later rate set that holds from the date it was set on");
        await IsRefused(RateSet("SNZD", 5, holdsFrom: "2027-02-28", requestId: "change-5"), ConstraintBroken, "a later rate set that holds from an earlier date");
        await IsRefused(RateSet("SNZD", 2, holdsFrom: "2027-05-01", requestId: "change-5"), KeyBroken, "a second rate set with one number");
        await IsRefused(RateSet("SNZD", 5, holdsFrom: "2027-05-01", requestId: "change-2"), IndexBroken, "a second rate set with one request id");
        await IsRefused(RateSet("SNZD", 5, holdsFrom: "2027-05-01", requestId: "change-5", setBy: string.Empty), ConstraintBroken, "a rate set that nobody set");

        await Succeeds(RateSet("SUSD", 1, "USD"), "the first rate sets of two products, each with no request id");
    }

    [Test]
    public async Task The_tiers_of_a_rate_set_and_what_a_tier_does_not_take()
    {
        await TheProducts();
        await Succeeds(RateSet("SNZD", 1));
        await Succeeds(RateSet("SNZD", 2, holdsFrom: "2027-04-01", requestId: "change-2"));
        await Succeeds(RateSet("SUSD", 1, "USD"));

        await IsRefused(Tier("SNZD", 1, 1, "100.00", "3.65"), ConstraintBroken, "a first tier from 100.00");
        await IsRefused(Tier("SNZD", 1, 1, "-1.00", "3.65"), ConstraintBroken, "a first tier from -1.00");
        await IsRefused(Tier("SNZD", 1, 2, "0", "3.65"), ConstraintBroken, "a second tier from zero");
        await Succeeds(Tier("SNZD", 1, 1, "0", "3.65"));
        await Succeeds(Tier("SNZD", 2, 1, "0", "1.825"));
        await Succeeds(Tier("SNZD", 2, 2, "10000.00", "3.65"));
        await Succeeds(Tier("SNZD", 2, 3, "50000.00", "0"));

        await IsRefused(Tier("SNZD", 1, 2, "100.00", "100.0001"), ConstraintBroken, "a rate of 100.0001");
        await IsRefused(Tier("SNZD", 1, 2, "100.00", "-0.0001"), ConstraintBroken, "a rate of -0.0001");
        await IsRefused(Tier("SNZD", 1, 0, "100.00", "3.65"), ConstraintBroken, "a place of 0");
        await IsRefused(Tier("SNZD", 1, 11, "100.00", "3.65"), ConstraintBroken, "a place of 11");
        await IsRefused(Tier("SNZD", 1, 2, "100.00", "3.65", "USD"), ConstraintBroken, "a tier in USD of a rate set in NZD");
        await IsRefused(Tier("SNZD", 3, 1, "0", "3.65"), ConstraintBroken, "a tier of a rate set that is not there");
        await IsRefused(Tier("SNZD", 2, 4, "10000.00", "3.65"), KeyBroken, "two tiers of one rate set from one amount");
        await IsRefused(Tier("SNZD", 2, 2, "20000.00", "3.65"), KeyBroken, "a second tier at one place");

        await Succeeds(Tier("SUSD", 1, 1, "0", "100", "USD"), "a rate of 100");
    }

    [Test]
    public async Task Nothing_of_a_product_of_a_rate_set_and_of_a_tier_is_ever_changed_or_removed()
    {
        await TheProducts();
        await Succeeds(RateSet("SNZD", 1));
        await Succeeds(Tier("SNZD", 1, 1, "0", "3.65"));

        foreach (var (table, column) in new[] { ("Product", "Name"), ("RateSet", "SetBy"), ("RateTier", "AnnualRate") })
        {
            Assert.That(await ErrorOf(Database.Core, $"UPDATE core.{table} SET {column} = {column}"), Is.EqualTo(PermissionDenied), $"update {table}");
        }

        foreach (var table in new[] { "RateTier", "RateSet", "Product" })
        {
            Assert.That(await ErrorOf(Database.Core, $"DELETE FROM core.{table}"), Is.EqualTo(PermissionDenied), $"delete {table}");
        }
    }

    [Test]
    public async Task Another_module_reads_no_table_of_the_products()
    {
        foreach (var table in new[] { "Product", "RateSet", "RateTier" })
        {
            Assert.That(await ErrorOf(Database.Channels, $"SELECT * FROM core.{table}"), Is.EqualTo(PermissionDenied), table);
        }
    }

    /// <summary>One that pays interest and one that pays none, both under deposits, and one that pays interest under deposits in USD.</summary>
    [Test]
    public async Task An_account_is_kept_to_the_currency_and_the_GL_account_of_its_product_for_good()
    {
        await TheProducts();
        await Succeeds(
            "INSERT INTO core.Customer (CustomerNumber, CustomerKind, Name, OpenedOn, OpenedBy, OpenedAt, RequestId) " +
            $"VALUES (N'C100001', N'person', N'Aroha Ngata', '2027-03-01', N'local', {At}, N'request-C100001')");

        await Succeeds(Account("A-1", "SNZD"));
        await Succeeds(Account("A-2", product: null));

        await IsRefused(Account("A-3", "SNZD", currency: "USD", glAccount: "2010-USD"), ConstraintBroken, "an account in USD under the product in NZD");
        await IsRefused(Account("A-3", "SNZD", glAccount: "2020-NZD"), ConstraintBroken, "an account under the product and under the second liability");
        await IsRefused(Account("A-3", "NONE"), ConstraintBroken, "an account under a product code that no product has");
        await IsRefused("UPDATE core.Account SET ProductCode = N'SNZD' WHERE AccountNumber = N'A-2'", PermissionDenied, "a product for the account that has none");
        Assert.That(
            await Scalar(Database.Core, "SELECT STRING_AGG(CONCAT(AccountNumber, ' ', COALESCE(ProductCode, N'none')), ', ') WITHIN GROUP (ORDER BY AccountNumber) FROM core.Account"),
            Is.EqualTo("A-1 SNZD, A-2 none"));
    }

    private async Task TheProducts()
    {
        await Succeeds(Product("SNZD"));
        await Succeeds(Product("CNZD", paysInterest: false, dayCount: null));
        await Succeeds(Product("SUSD", currency: "USD", glAccount: "2010-USD"));
    }

    private async Task Succeeds(string statement, string? why = null) => Assert.That(await ErrorOf(Database.Core, statement), Is.Null, why ?? statement);

    private async Task IsRefused(string statement, int error, string what) => Assert.That(await ErrorOf(Database.Core, statement), Is.EqualTo(error), what);

    private static string GlAccount(string number, string type, string currency, bool hasSubledger) =>
        "INSERT INTO core.GlAccount (GlAccountNumber, Name, GlAccountType, Currency, HasSubledger, OpenedOn, OpenedBy, OpenedAt) " +
        $"VALUES (N'{number}', N'A name', N'{type}', '{currency}', {Bit(hasSubledger)}, '2027-03-01', N'local', {At})";

    private static string Product(
        string code, string name = "A name", string currency = "NZD", string glAccount = "2010-NZD", bool hasSubledger = true, bool paysInterest = true, string? dayCount = "actual365",
        string openedBy = "local") =>
        "INSERT INTO core.Product (ProductCode, Name, Currency, GlAccountNumber, HasSubledger, PaysInterest, DayCount, OpenedOn, OpenedBy, OpenedAt) " +
        $"VALUES (N'{code}', N'{name}', '{currency}', N'{glAccount}', {Bit(hasSubledger)}, {Bit(paysInterest)}, {TextOrNull(dayCount)}, '2027-03-01', N'{openedBy}', {At})";

    private static string Interest(string code, string? expense, string? payable, bool? hasSubledger = false, bool paysInterest = true) =>
        "INSERT INTO core.Product (ProductCode, Name, Currency, GlAccountNumber, HasSubledger, PaysInterest, DayCount, OpenedOn, OpenedBy, OpenedAt, " +
        "InterestExpenseGlAccountNumber, InterestPayableGlAccountNumber, InterestHasSubledger) " +
        $"VALUES (N'{code}', N'A name', 'NZD', N'2010-NZD', 1, {Bit(paysInterest)}, {TextOrNull(paysInterest ? "actual365" : null)}, '2027-03-01', N'local', {At}, " +
        $"{TextOrNull(expense)}, {TextOrNull(payable)}, {(hasSubledger is { } has ? Bit(has).ToString(System.Globalization.CultureInfo.InvariantCulture) : "NULL")})";

    private static string Tax(
        string code, string? tax, string? expense = "5010-NZD", string? payable = "2090-NZD", bool? hasSubledger = false, bool paysInterest = true) =>
        Interest(code, expense, payable, hasSubledger, paysInterest)
            .Replace("InterestHasSubledger)", "InterestHasSubledger, TaxPayableGlAccountNumber)", StringComparison.Ordinal)[..^1] + $", {TextOrNull(tax)})";

    private static string Dormancy(string code, string days) =>
        Product(code).Replace("OpenedAt)", "OpenedAt, DormancyPeriodDays)", StringComparison.Ordinal)[..^1] + $", {days})";

    private static string RateSet(
        string product, int number, string currency = "NZD", string holdsFrom = "2027-03-01", string? requestId = null, bool paysInterest = true, string setBy = "local") =>
        "INSERT INTO core.RateSet (ProductCode, RateSetNumber, Currency, PaysInterest, HoldsFrom, SetOn, SetBy, SetAt, RequestId) " +
        $"VALUES (N'{product}', {number}, '{currency}', {Bit(paysInterest)}, '{holdsFrom}', '2027-03-01', N'{setBy}', {At}, {TextOrNull(requestId)})";

    private static string Tier(string product, int rateSet, int place, string from, string rate, string currency = "NZD") =>
        "INSERT INTO core.RateTier (ProductCode, RateSetNumber, Place, Currency, FromAmount, AnnualRate) " +
        $"VALUES (N'{product}', {rateSet}, {place}, '{currency}', {from}, {rate})";

    private static string Account(string number, string? product, string currency = "NZD", string glAccount = "2010-NZD") =>
        "INSERT INTO core.Account (AccountNumber, CustomerNumber, Currency, GlAccountNumber, HasSubledger, ProductCode, OpenedOn, OpenedBy, OpenedAt, RequestId) " +
        $"VALUES (N'{number}', N'C100001', '{currency}', N'{glAccount}', 1, {TextOrNull(product)}, '2027-03-01', N'local', {At}, N'request-{number}')";

    private static string TextOrNull(string? text) => text is null ? "NULL" : $"N'{text}'";

    private static int Bit(bool value) => value ? 1 : 0;
}
