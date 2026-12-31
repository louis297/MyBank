using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>
/// PE2 R36 and R37, and MG3 R34: a date that the fixture closes has its interest, and the check finds each way in which interest is not whole. The tests write the wrong
/// rows themselves, as the owner login, into a database of their own: the code would write none of them.
/// </summary>
[Parallelizable(ParallelScope.Children)]
public sealed class InterestBooksTests
{
    private const string At = "'2027-04-02T02:00:00+00:00'";

    private static readonly Currency Nzd = Currency.FromCode("NZD");

    /// <summary>The last day of a month, so that the second close pays what the first accrued.</summary>
    private static readonly FirstBusinessDate First = new(BusinessDate.Of(2027, 3, 31), CalendarMode.FastForward);

    [Test]
    public async Task A_core_with_no_accrual_is_whole()
    {
        await using var never = await TestRun.FreshDatabase();
        await using var none = await TestRun.FreshDatabase(first: First, currencies: [Nzd]);
        await none.OpenAccountWith(Money.Of(5m, Nzd));
        await none.MoveTheBusinessDateOn(2);

        Assert.That(await InterestBooks.Problems(never), Is.Empty);
        Assert.That(await InterestBooks.Problems(none), Is.Empty);
    }

    [Test]
    public async Task Dates_that_the_fixture_closed_have_their_interest_and_are_whole()
    {
        await using var its = await Interest.Make();

        Assert.That(await InterestBooks.Problems(its.Database), Is.Empty);
        Assert.That(
            await Sql.Scalar(its.Database.Core, "SELECT STRING_AGG(CONCAT(AccountId, ' ', BusinessDate, ' ', Amount), ', ') WITHIN GROUP (ORDER BY AccountId, BusinessDate) FROM core.Accrual"),
            Is.EqualTo("1 2027-03-31 0.10000000, 1 2027-04-01 0.10001000, 2 2027-03-31 0.00000000, 2 2027-04-01 0.00000000"));
        Assert.That(
            await Sql.Scalar(its.Database.Core, "SELECT STRING_AGG(CONCAT(AccountId, ' ', BusinessDate, ' ', AccruedInterest, ' ', Amount), ', ') FROM core.InterestPayment"),
            Is.EqualTo("1 2027-04-01 0.10000000 0.1000"));
        Assert.That(
            await Sql.Scalar(
                its.Database.Core,
                "SELECT CONCAT(expense.GlAccountType, ' ', expense.Currency, ' ', payable.GlAccountType, ' ', payable.Currency) FROM core.Product AS product " +
                "INNER JOIN core.GlAccount AS expense ON expense.GlAccountNumber = product.InterestExpenseGlAccountNumber " +
                "INNER JOIN core.GlAccount AS payable ON payable.GlAccountNumber = product.InterestPayableGlAccountNumber"),
            Is.EqualTo("expense NZD liability NZD"));
    }

    /// <summary>
    /// What a test writes into <see cref="Interest"/>, whose business date is 2027-04-02, and the lines that the check gives. The account 1 holds money and was
    /// paid once, the account 2 holds none, and the account 3 runs under a product that pays no interest.
    /// </summary>
    private static IEnumerable<TestCaseData> Wrong()
    {
        yield return Case(
            "An accrual of an account whose product pays no interest",
            ["the account {3}: it has accruals, and no product that names the GL accounts of its interest."],
            Accrual(3, "2027-03-31"), "INSERT INTO core.AccruedInterest (AccountId, Currency, Amount, AccruedThrough) VALUES (3, 'NZD', 0, '2027-03-31')");
        yield return Case(
            "An accrual from before the account was opened",
            [
                "the account {1}: it has an accrual of 2027-03-30, and was opened on 2027-03-31.",
                "the account {1}: its accrual of 2027-03-30 is by the rate set 1, and no rate set of its product held on that date.",
            ],
            Accrual(1, "2027-03-30"));
        yield return Case(
            "An accrual of the date on which the account was closed",
            ["the account {2}: it has an accrual of 2027-04-01, and was closed on 2027-04-01."],
            "INSERT INTO core.AccountStateChange (AccountId, FromState, ToState, Reason, ChangedOn, ChangedBy, ChangedAt, RequestId) " +
            $"VALUES (2, N'open', N'closed', N'Test', '2027-04-01', N'local', {At}, N'close-2')",
            "UPDATE core.AccountBalance SET AccountState = N'closed' WHERE AccountId = 2");
        yield return Case(
            "An accrual of a date to come",
            ["the account {2}: it has an accrual of 2027-04-03, and the business date is 2027-04-02."],
            Accrual(2, "2027-04-03"), "UPDATE core.AccruedInterest SET AccruedThrough = '2027-04-03' WHERE AccountId = 2");
        yield return Case(
            "An accrual by another balance",
            [
                "the account {1}: its accrual of 2027-03-31 was worked out from 999, and its lines up to that date add up to 1000.",
                "the account {1}: its accrual of 2027-03-31 is of 0.1, and by the rate set 1 a balance of 999 earns 0.0999.",
            ],
            "UPDATE core.Accrual SET Balance = 999 WHERE AccountId = 1 AND BusinessDate = '2027-03-31'");
        yield return Case(
            "An accrual of another amount",
            ["the account {1}: its accrual of 2027-04-01 is of 0.10002, and by the rate set 1 a balance of 1000.1 earns 0.10001."],
            "UPDATE core.Accrual SET Amount = 0.10002 WHERE AccountId = 1 AND BusinessDate = '2027-04-01'", "UPDATE core.AccruedInterest SET Amount = 0.10002 WHERE AccountId = 1");
        yield return Case(
            "Accruals that pass over a tier",
            [
                "the account {1}: its accrual of 2027-03-31 is of 0.1, and by the rate set 1 a balance of 1000 earns 0.15.",
                "the account {1}: its accrual of 2027-04-01 is of 0.10001, and by the rate set 1 a balance of 1000.1 earns 0.15002.",
            ],
            "INSERT INTO core.RateTier (ProductCode, RateSetNumber, Place, Currency, FromAmount, AnnualRate) VALUES (N'{product}', 1, 2, 'NZD', 500, 7.3)");
        yield return Case(
            "Accruals by a rate set that another had taken the place of",
            [
                "the account {1}: its accrual of 2027-04-01 is by the rate set 1, and the rate set 3 held on that date.",
                "the account {2}: its accrual of 2027-04-01 is by the rate set 1, and the rate set 3 held on that date.",
            ],
            RateSet(2, "2027-04-01"), RateSet(3, "2027-04-01"), RateSet(4, "2027-04-02"));
        yield return Case(
            "An accrual by a rate set that is not there",
            ["the account {1}: its accrual of 2027-03-31 is by the rate set 2, and the rate set 1 held on that date."],
            "UPDATE core.Accrual SET RateSetNumber = 2 WHERE AccountId = 1 AND BusinessDate = '2027-03-31'");
        yield return Case(
            "A date with no accrual",
            ["the account {2}: it has no accrual of 2027-03-31, whose accrual step ended."],
            "DELETE FROM core.Accrual WHERE AccountId = 2 AND BusinessDate = '2027-03-31'");
        yield return Case("Accruals with no interest row", ["the account {2}: it has accruals, and no interest row."], "DELETE FROM core.AccruedInterest WHERE AccountId = 2");
        yield return Case(
            "An interest row of another date",
            ["the account {2}: its interest row says 2027-03-31, and its last accrual is of 2027-04-01."],
            "UPDATE core.AccruedInterest SET AccruedThrough = '2027-03-31' WHERE AccountId = 2");
        yield return Case(
            "Accrued interest that is not the sum of the accruals",
            ["the account {1}: its accrued interest is 0.10002, and its accruals and interest adjustments since it last started again add up to 0.10001."],
            "UPDATE core.AccruedInterest SET Amount = 0.10002 WHERE AccountId = 1");
        yield return Case(
            "An interest payment of what no accruals say",
            ["the account {1}: its interest payment of 2027-04-01 paid the accrued interest 0.104, and the accruals and interest adjustments before it add up to 0.1."],
            "UPDATE core.InterestPayment SET AccruedInterest = 0.104");
        yield return Case(
            "An interest payment that was not rounded so",
            [
                "the account {1}: its interest payment of 2027-04-01 is of 0.1, and the accrued interest 0.105 that it paid rounds to 0.11.",
                "the account {1}: its interest payment of 2027-04-01 paid the accrued interest 0.105, and the accruals and interest adjustments before it add up to 0.1.",
            ],
            "UPDATE core.InterestPayment SET AccruedInterest = 0.105");
        foreach (var (what, change) in new[]
        {
            ("another kind", "PostingKind = N'movement'"), ("another who asked", "AskedBy = N'local'"),
        })
        {
            yield return Case($"An interest payment whose posting has {what}", [PostingIsNotIts], $"UPDATE core.Posting SET {change} WHERE PostingKind = N'interest'");
        }

        yield return Case(
            "An interest payment whose posting has another value date",
            [
                PostingIsNotIts,
                "the account {1}: it has no interest adjustment of 2027-04-01, whose adjustment step ended, and on which a line with an earlier value date was booked to it.",
            ],
            "UPDATE core.Posting SET ValueDate = '2027-03-31' WHERE PostingKind = N'interest'");
        yield return Case(
            "An interest payment whose posting debits another GL account",
            [PostingIsNotIts, "the GL account {payable}: it holds 0.2, and the accrued interest under it, rounded, adds up to 0.1."],
            "UPDATE core.PostingLine SET GlAccountId = (SELECT GlAccountId FROM core.GlAccount WHERE GlAccountNumber = N'{expense}') " +
            "WHERE Side = N'debit' AND PostingId = (SELECT PostingId FROM core.InterestPayment)");
        yield return Case(
            "A posting of the kind interest with no interest payment",
            ["the posting POSTING-1 of 2027-04-02: it is of the kind interest, and belongs to no interest payment."],
            $"INSERT INTO core.Posting (PostingReference, PostingKind, BookingDate, ValueDate, RecordedAt, AskedBy) VALUES (N'POSTING-1', N'interest', '2027-04-02', '2027-04-02', {At}, N'eod')");
        yield return Case(
            "A posting of the kind accrual that is none",
            [
                "the posting POSTING-2 of 2027-03-31: it is of the kind accrual, and names an account.",
                "the posting POSTING-2 of 2027-03-31: it is of the kind accrual, and has a line against the GL account {cash}, which no product names for its interest.",
            ],
            "UPDATE core.Posting SET PostingKind = N'accrual', PostingReference = N'POSTING-2' WHERE PostingId = (SELECT MIN(PostingId) FROM core.Posting)");
        yield return Case(
            "An interest payable that holds another sum",
            ["the GL account {payable}: it holds 0.11, and the accrued interest under it, rounded, adds up to 0.1."],
            "UPDATE core.PostingLine SET Amount = 0.11 WHERE PostingId = (SELECT MIN(PostingId) FROM core.Posting WHERE PostingKind = N'accrual')");
        yield return Case(
            "An interest expense that is none",
            ["the product {product}: the GL account {expense} of its interest expense is of the type asset."],
            "UPDATE core.GlAccount SET GlAccountType = N'asset' WHERE GlAccountNumber = N'{expense}'");
        yield return Case(
            "An interest payable that is no liability",
            ["the product {product}: the GL account {payable} of its interest payable is of the type equity."],
            "UPDATE core.GlAccount SET GlAccountType = N'equity' WHERE GlAccountNumber = N'{payable}'");
    }

    private const string PostingIsNotIts = "the account {1}: its interest payment of 2027-04-01 has a posting that is not that of an interest payment of 0.1.";

    private static TestCaseData Case(string name, string[] expected, params string[] statements) => new TestCaseData(expected, statements).SetName(name);

    [TestCaseSource(nameof(Wrong))]
    public async Task The_check_names_what_is_wrong(string[] expected, string[] statements)
    {
        await using var its = await Interest.Make();
        foreach (var statement in statements)
        {
            await Sql.Scalar(its.Database.Owner, its.Named(statement));
        }

        Assert.That(await InterestBooks.Problems(its.Database), Is.EqualTo(expected.Select(its.Named)));
    }

    /// <summary>
    /// What a test writes of what was taken on, and the lines that the check gives (MG3 R34). The accounts 1 and 2 are those of <see cref="Interest"/>, opened on
    /// 2027-03-31. The accounts 4, under the product that pays interest, and 5, under one that pays none, were opened on the business date 2027-04-02, and have no
    /// accrual.
    /// </summary>
    private static IEnumerable<TestCaseData> WhatWasTakenOn()
    {
        yield return Case(
            "Taken on with interest, and not accrued yet",
            [], TakenOn(4, "2027-04-01"), Opening(4, 13.16m, "2027-04-01"), InterestRow(4, 13.16m, "2027-04-01"), PostingOfAPage(13.16m));
        yield return Case("Taken on under a product that pays no interest", [], TakenOn(5, "2027-04-01"));
        yield return Case(
            "Taken on with interest, and accrued since",
            [], TakenOn(2, "2027-03-30"), Opening(2, 13.164m, "2027-03-30"), "UPDATE core.AccruedInterest SET Amount = 13.164 WHERE AccountId = 2", PostingOfAPage(13.16m));
        yield return Case(
            "Taken on with interest that its first interest payment left out",
            ["the account {1}: its interest payment of 2027-04-01 paid the accrued interest 0.1, and the accruals and interest adjustments before it add up to 0.3."],
            TakenOn(1, "2027-03-30"), Opening(1, 0.2m, "2027-03-30"));
        yield return Case(
            "Taken on with interest that its interest row left out",
            ["the account {2}: its accrued interest is 0, and its accruals and interest adjustments since it last started again add up to 13.16."],
            TakenOn(2, "2027-03-30"), Opening(2, 13.16m, "2027-03-30"));
        yield return Case(
            "An opening accrued interest under a product that pays no interest",
            ["the account {5}: it has an opening accrued interest, and no product that names the GL accounts of its interest."],
            TakenOn(5, "2027-04-01"), Opening(5, 0, "2027-04-01"), InterestRow(5, 0, "2027-04-01"));
        yield return Case(
            "Taken on under a product that pays interest with no opening accrued interest",
            ["the account {4}: it was taken on under a product that pays interest, and has no opening accrued interest."],
            TakenOn(4, "2027-04-01"));
        yield return Case(
            "An opening accrued interest and no interest row",
            ["the account {4}: it has an opening accrued interest, and no interest row."],
            TakenOn(4, "2027-04-01"), Opening(4, 0, "2027-04-01"));
        yield return Case(
            "An interest row of another date than the opening accrued interest",
            ["the account {4}: its interest row says 2027-04-02, and its opening accrued interest is as at 2027-04-01."],
            TakenOn(4, "2027-04-01"), Opening(4, 0, "2027-04-01"), InterestRow(4, 0, "2027-04-02"));
        yield return Case(
            "An interest row of another amount than the opening accrued interest",
            ["the account {4}: its accrued interest is 13.17, and its accruals and interest adjustments since it last started again add up to 13.16."],
            TakenOn(4, "2027-04-01"), Opening(4, 13.16m, "2027-04-01"), InterestRow(4, 13.17m, "2027-04-01"), PostingOfAPage(13.17m));
        yield return Case(
            "An interest payable that does not hold the opening accrued interest",
            ["the GL account {payable}: it holds 0.1, and the accrued interest under it, rounded, adds up to 13.26."],
            TakenOn(4, "2027-04-01"), Opening(4, 13.16m, "2027-04-01"), InterestRow(4, 13.16m, "2027-04-01"));
    }

    [TestCaseSource(nameof(WhatWasTakenOn))]
    public async Task The_check_names_what_is_wrong_of_what_was_taken_on(string[] expected, string[] statements)
    {
        await using var its = await Interest.Make();
        var (four, five) = (await its.Database.OpenAccount(ProductCode.Of(its.Names["{product}"])), await its.Database.OpenAccount(Nzd));
        string Named(string text) => its.Named(text).Replace("{4}", four.Value, StringComparison.Ordinal).Replace("{5}", five.Value, StringComparison.Ordinal);
        foreach (var statement in statements)
        {
            await Sql.Scalar(its.Database.Owner, Named(statement));
        }

        Assert.That(await InterestBooks.Problems(its.Database), Is.EqualTo(expected.Select(Named)));
    }

    private static string TakenOn(int account, string asAt) =>
        $"INSERT INTO core.AccountTakenOn (AccountId, BatchNumber, AsAt, FirstOpenedOn, UnusedSince) VALUES ({account}, 1, '{asAt}', '2025-03-22', '2025-09-09')";

    private static string Opening(int account, decimal amount, string asAt) =>
        FormattableString.Invariant($"INSERT INTO core.OpeningAccruedInterest (AccountId, Currency, Amount, AsAt) VALUES ({account}, 'NZD', {amount}, '{asAt}')");

    private static string InterestRow(int account, decimal amount, string through) =>
        FormattableString.Invariant($"INSERT INTO core.AccruedInterest (AccountId, Currency, Amount, AccruedThrough) VALUES ({account}, 'NZD', {amount}, '{through}')");

    /// <summary>The posting of the opening accrued interest of a page, which is of the kind accrual.</summary>
    private static string PostingOfAPage(decimal amount) =>
        "INSERT INTO core.Posting (PostingReference, PostingKind, BookingDate, ValueDate, RecordedAt, AskedBy) " +
        $"VALUES (N'OPN-000001-I-4', N'accrual', '2027-04-02', '2027-04-02', {At}, N'load'); DECLARE @posting bigint = SCOPE_IDENTITY(); " +
        string.Concat(new[] { (Place: 1, Side: "debit", GlAccount: "{expense}"), (Place: 2, Side: "credit", GlAccount: "{payable}") }.Select(line =>
            "INSERT INTO core.PostingLine (PostingId, Place, GlAccountId, Side, Amount, Currency, HasSubledger) " +
            FormattableString.Invariant($"SELECT @posting, {line.Place}, GlAccountId, N'{line.Side}', {amount}, Currency, HasSubledger ") +
            $"FROM core.GlAccount WHERE GlAccountNumber = N'{line.GlAccount}'; "));

    /// <summary>A zero accrual of an account that holds nothing.</summary>
    private static string Accrual(int account, string date) =>
        $"INSERT INTO core.Accrual (AccountId, BusinessDate, Currency, Amount, Balance, RateSetNumber) VALUES ({account}, '{date}', 'NZD', 0, 0, 1)";

    /// <summary>A later rate set of the product, which pays 7.3 on every balance and was set on 2027-03-31.</summary>
    private static string RateSet(int number, string holdsFrom) =>
        "INSERT INTO core.RateSet (ProductCode, RateSetNumber, Currency, PaysInterest, HoldsFrom, SetOn, SetBy, SetAt, RequestId) " +
        $"VALUES (N'{{product}}', {number}, 'NZD', 1, '{holdsFrom}', '2027-03-31', N'local', {At}, N'rates-{number}'); " +
        $"INSERT INTO core.RateTier (ProductCode, RateSetNumber, Place, Currency, FromAmount, AnnualRate) VALUES (N'{{product}}', {number}, 1, 'NZD', 0, 7.3)";

    /// <summary>A core that has closed 2027-03-31 and 2027-04-01, with an account that earns interest, one that holds nothing, and one whose product pays none.</summary>
    private sealed record Interest(TestDatabase Database, IReadOnlyDictionary<string, string> Names) : IAsyncDisposable
    {
        public static async Task<Interest> Make()
        {
            var database = await TestRun.FreshDatabase(first: First, currencies: [Nzd]);
            var cash = await database.OpenGlAccount(GlAccountType.Asset, Nzd);
            var pair = await database.OpenInterestGlAccounts(Nzd);
            var tiers = Tiers.Of([Tier.Of(Money.Zero(Nzd), AnnualRate.Of(3.65m))]);
            var product = await database.OpenProduct(Nzd, dayCount: DayCountWord.Of("actual365"), tiers: tiers, interestGlAccounts: pair);
            var names = new Dictionary<string, string>
            {
                ["{cash}"] = cash.Value,
                ["{expense}"] = pair.Expense.Value,
                ["{payable}"] = pair.Payable.Value,
                ["{product}"] = product.Value,
                ["{1}"] = (await database.OpenAccountWith(Money.Of(1000m, Nzd), product, cash)).Value,
                ["{2}"] = (await database.OpenAccount(product)).Value,
                ["{3}"] = (await database.OpenAccount(Nzd)).Value,
            };
            await database.MoveTheBusinessDateOn(2);
            return new Interest(database, names);
        }

        /// <summary>The text, with what the fixture made in place of the names.</summary>
        public string Named(string text) => Names.Aggregate(text, (all, name) => all.Replace(name.Key, name.Value, StringComparison.Ordinal));

        public ValueTask DisposeAsync() => Database.DisposeAsync();
    }
}
