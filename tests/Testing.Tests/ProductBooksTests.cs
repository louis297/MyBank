using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Rates;
using MyBank.Primitives;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>
/// PE1 R24: the check finds each way in which the products are not whole. The tests write the wrong rows themselves, as the owner login, into a
/// database of their own: the use cases would write none of them.
/// </summary>
[Parallelizable(ParallelScope.Children)]
public sealed class ProductBooksTests
{
    private const string At = "'2027-03-01T02:00:00+00:00'";

    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly FirstBusinessDate First = new(BusinessDate.Of(2027, 3, 1), CalendarMode.FastForward);

    [Test]
    public async Task Products_whose_rates_were_changed_and_one_change_replaced_are_whole()
    {
        await using var database = await TestRun.FreshDatabase(first: First, currencies: [Nzd]);
        await database.OpenProduct(Nzd);
        var code = await database.OpenProduct(Nzd, dayCount: DayCountWord.Of("actual365"), tiers: OneTier(3.65m));
        var changing = new RateChanging(
            LedgerStore.Transactions(database.Core),
            new BusinessDateTaking(new BankCalendar(FirstBusinessDate.Zone, EodStartTime.Midnight), TimeProvider.System),
            TimeProvider.System,
            NullLogger<RateChanging>.Instance);
        await database.MoveTheBusinessDateOn(1);
        foreach (var (request, day, rate) in new[] { ("change-1", 5, 36.5m), ("change-2", 5, 4.38m), ("change-3", 4, 4m) })
        {
            var change = new RateChange(code, BusinessDate.Of(2027, 3, day), OneTier(rate));
            Assert.That(await changing.Change(RequestId.Of(request), change, AskedBy.Of("test"), CancellationToken.None), Is.InstanceOf<ChangeRatesOutcome.Changed>());
        }

        await database.OpenAccount(Nzd);

        Assert.That(await ProductBooks.Problems(database), Is.Empty);
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
    }

    /// <summary>What a test writes beside whole books, and the one line that the check gives of the product P. The business date is 2027-03-01, and deposits was opened on it.</summary>
    private static IEnumerable<TestCaseData> Wrong()
    {
        yield return Case("A product that pays interest with no rate set", "it pays interest, and has no rate set 1.", Product());
        yield return Case(
            "A first rate set that was not set on the opening of its product",
            "its rate set 1 was set on 2027-02-28, and it was opened on 2027-03-01.",
            Product(), RateSet(1, "2027-02-28", "2027-02-28"), Tier(1, 1, "0"));
        yield return Case(
            "Rate sets with a number left out",
            "the numbers of its rate sets are 1, 3.",
            Product(), RateSet(1), Tier(1, 1, "0"), RateSet(3, holdsFrom: "2027-03-02"), Tier(3, 1, "0"));
        yield return Case(
            "A rate set that was set before the one below it",
            "its rate set 2 was set on 2027-02-28, and the rate set 1 on 2027-03-01.",
            Product(), RateSet(1), Tier(1, 1, "0"), RateSet(2, "2027-02-28", "2027-03-02"), Tier(2, 1, "0"));
        yield return Case(
            "A rate set that was set after the business date",
            "its rate set 2 was set on 2027-03-02, and the business date is 2027-03-01.",
            Product(), RateSet(1), Tier(1, 1, "0"), RateSet(2, "2027-03-02", "2027-03-03"), Tier(2, 1, "0"));
        yield return Case("A rate set with no tier", "its rate set 1 has 0 tiers.", Product(), RateSet(1));
        yield return Case(
            "Tiers with a place left out",
            "the places of the tiers of its rate set 1 are 1, 3.",
            Product(), RateSet(1), Tier(1, 1, "0"), Tier(1, 3, "100"));
        yield return Case(
            "A third tier from below the second",
            "the tier 3 of its rate set 1 begins at 99, and the tier 2 at 100.",
            Product(), RateSet(1), Tier(1, 1, "0"), Tier(1, 2, "100"), Tier(1, 3, "99"));
        yield return Case(
            "An amount that its currency cannot hold",
            "the tier 2 of its rate set 1 begins at 10.005, which is no amount in NZD.",
            Product(), RateSet(1), Tier(1, 1, "0"), Tier(1, 2, "10.005"));
        yield return Case(
            "A product that was opened before its GL account",
            "it was opened on 2027-02-28, and its GL account {deposits} on 2027-03-01.",
            Product(openedOn: "2027-02-28", dayCount: null));
        yield return Case(
            "A product that was opened after the business date",
            "it was opened on 2027-03-02, and the business date is 2027-03-01.",
            Product(openedOn: "2027-03-02", dayCount: null));
        yield return Case(
            "A day count that is no word of one",
            "its day count is Actual/365, which is no word of one.",
            Product(dayCount: "Actual/365"), RateSet(1), Tier(1, 1, "0"));
    }

    private static TestCaseData Case(string name, string expected, params string[] statements) => new TestCaseData(expected, statements).SetName(name);

    [TestCaseSource(nameof(Wrong))]
    public async Task The_check_names_the_product_that_is_wrong(string expected, string[] statements)
    {
        await using var database = await TestRun.FreshDatabase(first: First, currencies: [Nzd]);
        var deposits = (await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true)).Value;
        await database.OpenProduct(Nzd, dayCount: DayCountWord.Of("actual365"), tiers: OneTier(3.65m));
        foreach (var statement in statements)
        {
            await Sql.Scalar(database.Owner, statement.Replace("{deposits}", deposits, StringComparison.Ordinal));
        }

        Assert.That(await ProductBooks.Problems(database), Is.EqualTo(new[] { $"the product P: {expected.Replace("{deposits}", deposits, StringComparison.Ordinal)}" }));
    }

    [Test]
    public async Task The_check_names_the_account_that_was_opened_before_its_product()
    {
        await using var database = await TestRun.FreshDatabase(first: First, currencies: [Nzd]);
        var deposits = await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true);
        var (customer, product) = (await database.OpenCustomer(), await database.OpenProduct(Nzd, deposits));
        await Sql.Scalar(
            database.Owner,
            "INSERT INTO core.Account (AccountNumber, CustomerNumber, Currency, GlAccountNumber, HasSubledger, ProductCode, OpenedOn, OpenedBy, OpenedAt, RequestId) " +
            $"VALUES (N'A-1', N'{customer}', 'NZD', N'{deposits}', 1, N'{product}', '2027-02-28', N'test', {At}, N'request-A-1')");

        Assert.That(await ProductBooks.Problems(database), Is.EqualTo(new[] { $"the account A-1: it was opened on 2027-02-28, and its product {product} on 2027-03-01." }));
    }

    private static string Product(string openedOn = "2027-03-01", string? dayCount = "actual365") =>
        "INSERT INTO core.Product (ProductCode, Name, Currency, GlAccountNumber, HasSubledger, PaysInterest, DayCount, OpenedOn, OpenedBy, OpenedAt) " +
        $"VALUES (N'P', N'A name', 'NZD', N'{{deposits}}', 1, {(dayCount is null ? "0, NULL" : $"1, N'{dayCount}'")}, '{openedOn}', N'test', {At})";

    private static string RateSet(int number, string setOn = "2027-03-01", string holdsFrom = "2027-03-01") =>
        "INSERT INTO core.RateSet (ProductCode, RateSetNumber, Currency, PaysInterest, HoldsFrom, SetOn, SetBy, SetAt, RequestId) " +
        $"VALUES (N'P', {number}, 'NZD', 1, '{holdsFrom}', '{setOn}', N'test', {At}, {(number == 1 ? "NULL" : $"N'change-{number}'")})";

    private static string Tier(int rateSet, int place, string from) =>
        $"INSERT INTO core.RateTier (ProductCode, RateSetNumber, Place, Currency, FromAmount, AnnualRate) VALUES (N'P', {rateSet}, {place}, 'NZD', {from}, 3.65)";

    private static Tiers OneTier(decimal rate) => Tiers.Of(Core.Products.Domain.Tier.Of(Money.Zero(Nzd), AnnualRate.Of(rate)));
}
