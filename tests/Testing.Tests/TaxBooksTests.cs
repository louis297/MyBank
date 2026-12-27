using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>
/// PE4 R28 and R29: a customer of the fixture is exempt from tax, and the check of interest finds each way in which tax is not whole. The tests write the
/// withholdings and the wrong rows themselves, as the owner login, into a database of their own: the code would write none of the wrong ones.
/// </summary>
[Parallelizable(ParallelScope.Children)]
public sealed class TaxBooksTests
{
    private const string At = "'2027-04-02T02:00:00+00:00'";

    private static readonly Currency Nzd = Currency.FromCode("NZD");

    private static readonly FirstBusinessDate First = new(BusinessDate.Of(2027, 3, 31), CalendarMode.FastForward);

    [Test]
    public async Task A_customer_of_the_fixture_is_exempt_from_tax_from_the_business_date_on_unless_the_test_asks_for_none()
    {
        await using var database = await TestRun.FreshDatabase(first: First, currencies: [Nzd]);
        await database.MoveTheBusinessDateOn(1);

        await database.OpenCustomer();
        await database.OpenCustomerWithNoTaxData();

        Assert.That(
            await Sql.Scalar(
                database.Core, "SELECT STRING_AGG(CONCAT(CustomerNumber, ' ', TaxDataNumber, ' ', HoldsFrom, ' ', TaxNumber, ' ', ISNULL(CAST(ChosenRate AS nvarchar), '-'), ' ', Exempt), ', ') FROM core.CustomerTaxData"),
            Is.EqualTo("C100001 1 2027-04-01 49091850 - 1"));
    }

    [Test]
    public async Task A_core_whose_interest_payments_have_their_withholdings_is_whole()
    {
        await using var its = await Taxed.Make();

        Assert.That(await InterestBooks.Problems(its.Database), Is.Empty);
    }

    /// <summary>
    /// What a test writes into <see cref="Taxed"/>, whose business date is 2027-04-02, and the lines that the check gives. The accounts 1, 2 and 3 were each paid
    /// 0.10 on 2027-04-01. The customer of the account 1 chose 17.5 and was taxed 0.02, that of the account 2 gave nothing and was taxed 0.05, and that of
    /// the account 3 is exempt.
    /// </summary>
    private static IEnumerable<TestCaseData> Wrong()
    {
        yield return Case(
            "A withholding under a product that names no tax payable",
            [
                $"{Of1} has a withholding, and its product names no tax payable.",
                $"{Of1} has a withholding whose posting is not that of a tax of 0.02.",
                $"{Of2} has a withholding, and its product names no tax payable.",
                $"{Of2} has a withholding whose posting is not that of a tax of 0.05.",
                $"{Of3} has a withholding, and its product names no tax payable.",
            ],
            "UPDATE core.Product SET TaxPayableGlAccountNumber = NULL");
        yield return Case(
            "An interest payment on the cycle with no withholding",
            [$"{Of3} has no withholding, and its product names a tax payable."],
            "DELETE FROM core.Withholding WHERE InterestPaymentId = 3");
        yield return Case(
            "An interest payment off the cycle with no withholding",
            [$"{Of3} has no withholding, and its product names a tax payable."],
            "DELETE FROM core.Withholding WHERE InterestPaymentId = 3", "UPDATE core.InterestPayment SET OffCycle = 1 WHERE InterestPaymentId = 3");
        yield return Case(
            "A withholding that says another account",
            [$"{Of3} has a withholding that says another account or another currency."],
            "UPDATE core.Withholding SET AccountId = 4 WHERE InterestPaymentId = 3");
        yield return Case(
            "A withholding that says another customer",
            [$"{Of2} has a withholding that says the customer C100003, and the customer of the account is C100002."],
            "UPDATE core.Withholding SET CustomerNumber = N'C100003' WHERE InterestPaymentId = 2");
        yield return Case(
            "A withholding by no tax data, where a record held",
            [
                $"{Of1} has a withholding by no tax data of the customer C100001, and what held was the record 1.",
                $"{Of1} has a withholding of 0.02, and the tax rule gives 0.05 for 0.1 at 45.",
            ],
            "UPDATE core.Withholding SET TaxDataNumber = NULL, Treatment = N'noTaxNumber', Rate = 45 WHERE InterestPaymentId = 1");
        yield return Case(
            "A withholding by a record that does not hold yet",
            [$"{Of3} has a withholding by the record 2 of the customer C100003, and what held was the record 1."],
            TaxData("C100003", 2, holdsFrom: "2027-04-02", setOn: "2027-04-02", exempt: true),
            "UPDATE core.Withholding SET TaxDataNumber = 2 WHERE InterestPaymentId = 3");
        yield return Case(
            "A withholding of another treatment",
            [$"{Of1} has a withholding of the treatment defaultRate at 17.5, and the tax rule gives chosenRate at 17.5."],
            "UPDATE core.Withholding SET Treatment = N'defaultRate' WHERE InterestPaymentId = 1");
        yield return Case(
            "A withholding at another rate",
            [$"{Of1} has a withholding of the treatment chosenRate at 18, and the tax rule gives chosenRate at 17.5."],
            "UPDATE core.Withholding SET Rate = 18 WHERE InterestPaymentId = 1");
        yield return Case(
            "A withholding of an exempt customer who is not",
            [$"{Of3} has a withholding of the treatment exempt, and the tax rule gives defaultRate at 33."],
            "UPDATE core.CustomerTaxData SET Exempt = 0 WHERE CustomerNumber = N'C100003'");
        yield return Case(
            "A withholding of another amount",
            [$"{Of1} has a withholding of 0.03, and the tax rule gives 0.02 for 0.1 at 17.5."],
            "UPDATE core.Withholding SET Amount = 0.03 WHERE InterestPaymentId = 1", "UPDATE core.PostingLine SET Amount = 0.03 WHERE PostingId = {tax-1}", Balance("1000.07"));
        yield return Case(
            "A withholding of more than the interest",
            [
                $"{Of1} has a withholding of 0.11, and the tax rule gives 0.02 for 0.1 at 17.5.",
                $"{Of1} has a withholding of 0.11, which is more than the interest of 0.1.",
            ],
            "UPDATE core.Withholding SET Amount = 0.11 WHERE InterestPaymentId = 1", "UPDATE core.PostingLine SET Amount = 0.11 WHERE PostingId = {tax-1}", Balance("999.99"));
        yield return Case(
            "A withholding whose posting has another who asked",
            [$"{Of1} has a withholding whose posting is not that of a tax of 0.02."],
            "UPDATE core.Posting SET AskedBy = N'local' WHERE PostingId = {tax-1}");
        yield return Case(
            "A withholding whose posting has another date",
            [$"{Of1} has a withholding whose posting is not that of a tax of 0.02."],
            "UPDATE core.Posting SET BookingDate = '2027-04-02', ValueDate = '2027-04-02' WHERE PostingId = {tax-1}", Balance("1000.1"));
        yield return Case(
            "A withholding whose posting has another kind",
            [
                $"{Of1} has a withholding whose posting is not that of a tax of 0.02.",
                "the GL account {tax}: it holds 0.05 by its lines of the kind tax, and the withholdings under it add up to 0.07.",
            ],
            "UPDATE core.Posting SET PostingKind = N'movement' WHERE PostingId = {tax-1}");
        yield return Case(
            "A withholding whose posting credits another GL account",
            [
                $"{Of1} has a withholding whose posting is not that of a tax of 0.02.",
                "the GL account {tax}: it holds 0.05 by its lines of the kind tax, and the withholdings under it add up to 0.07.",
            ],
            "UPDATE core.PostingLine SET GlAccountId = (SELECT GlAccountId FROM core.GlAccount WHERE GlAccountNumber = N'{cash}') WHERE Side = N'credit' AND PostingId = {tax-1}");
        yield return Case(
            "A posting of the kind tax with no withholding",
            ["the posting POSTING-1 of 2027-04-02: it is of the kind tax, and belongs to no withholding."],
            $"INSERT INTO core.Posting (PostingReference, PostingKind, BookingDate, ValueDate, RecordedAt, AskedBy) VALUES (N'POSTING-1', N'tax', '2027-04-02', '2027-04-02', {At}, N'eod')");
        yield return Case(
            "A tax payable that holds another sum",
            [
                $"{Of1} has a withholding whose posting is not that of a tax of 0.02.",
                "the GL account {tax}: it holds 0.08 by its lines of the kind tax, and the withholdings under it add up to 0.07.",
            ],
            "INSERT INTO core.PostingLine (PostingId, Place, GlAccountId, HasSubledger, Currency, Side, Amount) " +
            "SELECT {tax-1}, 3, GlAccountId, 0, 'NZD', N'credit', 0.01 FROM core.GlAccount WHERE GlAccountNumber = N'{tax}'");
        yield return Case(
            "A tax payable that is no liability",
            ["the product {product}: the GL account {tax} of its tax payable is of the type equity."],
            "UPDATE core.GlAccount SET GlAccountType = N'equity' WHERE GlAccountNumber = N'{tax}'");
        yield return Case(
            "Tax data records with a gap in their numbers",
            ["the customer C100004: its tax data records have the numbers 1, 3."],
            TaxData("C100004", 3, holdsFrom: "2027-04-02", setOn: "2027-04-02", exempt: true));
        yield return Case(
            "A tax data record of a date to come",
            ["the customer C100004: its tax data record 2 was set on 2027-04-03, and the business date is 2027-04-02."],
            TaxData("C100004", 2, holdsFrom: "2027-04-03", setOn: "2027-04-03", exempt: true));
    }

    private const string Of1 = "the account {1}: its interest payment of 2027-04-01";
    private const string Of2 = "the account {2}: its interest payment of 2027-04-01";
    private const string Of3 = "the account {3}: its interest payment of 2027-04-01";

    [TestCaseSource(nameof(Wrong))]
    public async Task The_check_names_what_is_wrong_of_tax(string[] expected, string[] statements)
    {
        await using var its = await Taxed.Make();
        foreach (var statement in statements)
        {
            await Sql.Scalar(its.Database.Owner, its.Named(statement));
        }

        Assert.That(await InterestBooks.Problems(its.Database), Is.EqualTo(expected.Select(its.Named)));
    }

    /// <summary>R17: tax data that was set after an interest payment off the cycle, on its date and from it, holds on that date and was not what the payment was taxed by.</summary>
    [TestCase(true, "2027-04-01", true, TestName = "Off_the_cycle_by_a_record_that_another_of_the_same_date_replaced_later")]
    [TestCase(true, "2027-03-31", false, TestName = "Off_the_cycle_by_a_record_that_had_been_replaced_the_day_before")]
    [TestCase(false, "2027-04-01", false, TestName = "On_the_cycle_by_a_record_that_was_replaced_before_the_close")]
    public async Task The_check_allows_what_was_set_after_an_interest_payment_of_its_date(bool offCycle, string setOn, bool allowed)
    {
        await using var its = await Taxed.Make();
        await Sql.Scalar(its.Database.Owner, $"UPDATE core.InterestPayment SET OffCycle = {(offCycle ? 1 : 0)} WHERE InterestPaymentId = 1");
        await Sql.Scalar(its.Database.Owner, TaxData("C100001", 2, holdsFrom: "2027-04-01", setOn, chosenRate: 33));

        Assert.That(
            await InterestBooks.Problems(its.Database),
            Is.EqualTo(allowed ? [] : new[] { its.Named($"{Of1} has a withholding by the record 1 of the customer C100001, and what held was the record 2.") }));
    }

    /// <summary>R12: the date of a record decides whether it holds, and not its number.</summary>
    [Test]
    public async Task Records_that_were_not_set_in_the_order_of_their_dates_are_held_to_which_of_them_holds()
    {
        await using var its = await Taxed.Make();
        await Sql.Scalar(its.Database.Owner, "UPDATE core.CustomerTaxData SET HoldsFrom = '2027-04-02' WHERE CustomerNumber = N'C100001'");
        await Sql.Scalar(its.Database.Owner, TaxData("C100001", 2, holdsFrom: "2027-03-31", setOn: "2027-03-31", chosenRate: 17.5m));

        Assert.That(
            await InterestBooks.Problems(its.Database),
            Is.EqualTo(new[] { its.Named($"{Of1} has a withholding by the record 1 of the customer C100001, and what held was the record 2.") }));

        await Sql.Scalar(its.Database.Owner, "UPDATE core.Withholding SET TaxDataNumber = 2 WHERE InterestPaymentId = 1");
        Assert.That(await InterestBooks.Problems(its.Database), Is.Empty);
    }

    [Test]
    public async Task The_check_goes_by_the_tax_rule_of_the_test()
    {
        await using var its = await Taxed.Make();

        Assert.That(await InterestBooks.Problems(its.Database, new NothingIsTaxed()), Is.EqualTo(new[]
        {
            its.Named($"{Of1} has a withholding of the treatment chosenRate at 17.5, and the tax rule gives exempt."),
            its.Named($"{Of1} has a withholding of 0.02, and the tax rule gives 0 for 0.1 at 17.5."),
            its.Named($"{Of2} has a withholding of the treatment noTaxNumber at 45, and the tax rule gives exempt."),
            its.Named($"{Of2} has a withholding of 0.05, and the tax rule gives 0 for 0.1 at 45."),
        }));
    }

    private static TestCaseData Case(string name, string[] expected, params string[] statements) => new TestCaseData(expected, statements).SetName(name);

    /// <summary>Has the last accrual of the account 1 say what its lines add up to, once the test has changed one of them, and what that earns in a day at 3.65.</summary>
    private static string Balance(string balance) =>
        $"UPDATE core.Accrual SET Balance = {balance}, Amount = {balance} * 0.0001 WHERE AccountId = 1 AND BusinessDate = '2027-04-01'; " +
        $"UPDATE core.AccruedInterest SET Amount = {balance} * 0.0001 WHERE AccountId = 1";

    private static string TaxData(string customer, int number, string holdsFrom, string setOn, decimal? chosenRate = null, bool exempt = false) =>
        "INSERT INTO core.CustomerTaxData (CustomerNumber, TaxDataNumber, HoldsFrom, TaxNumber, ChosenRate, Exempt, SetOn, SetBy, SetAt, RequestId) " +
        FormattableString.Invariant(
            $"VALUES (N'{customer}', {number}, '{holdsFrom}', N'49091850', {(chosenRate is { } rate ? rate.ToString(System.Globalization.CultureInfo.InvariantCulture) : "NULL")}, {(exempt ? 1 : 0)}, '{setOn}', N'local', {At}, N'td-{customer}-{number}')");

    private sealed class NothingIsTaxed : ITaxRule
    {
        public string Word => "none";

        public TaxNumber? Read(string? text) => null;

        public string? ReasonToRefuse(Core.Accounts.Domain.CustomerKind kind, TaxData taxData, BusinessDate from) => null;

        public TaxTreatment Treat(Core.Accounts.Domain.CustomerKind kind, TaxData? taxData, BusinessDate date) => TaxTreatment.Exempt;

        public Money TaxOf(Money interest, TaxRate rate) => Money.Zero(interest.Currency);
    }

    /// <summary>
    /// A core that has closed 2027-03-31 and 2027-04-01, with three accounts that each held 1,000.00 and were paid 0.10, and one that holds nothing. The
    /// withholdings and their postings are what the test wrote, so that each is there whatever the pay step does.
    /// </summary>
    private sealed record Taxed(TestDatabase Database, IReadOnlyDictionary<string, string> Names) : IAsyncDisposable
    {
        public static async Task<Taxed> Make()
        {
            var database = await TestRun.FreshDatabase(first: First, currencies: [Nzd]);
            var (cash, tax) = (await database.OpenGlAccount(GlAccountType.Asset, Nzd), await database.OpenTaxPayable(Nzd));
            var tiers = Tiers.Of([Tier.Of(Money.Zero(Nzd), AnnualRate.Of(3.65m))]);
            var product = await database.OpenProduct(Nzd, dayCount: DayCountWord.Of("actual365"), tiers: tiers, taxPayable: tax);
            var names = new Dictionary<string, string> { ["{cash}"] = cash.Value, ["{tax}"] = tax.Value, ["{product}"] = product.Value };
            foreach (var place in new[] { 1, 2, 3 })
            {
                names[$"{{{place}}}"] = (await database.OpenAccountWith(Money.Of(1000m, Nzd), product, cash)).Value;
            }

            names["{4}"] = (await database.OpenAccount(product)).Value;
            await database.MoveTheBusinessDateOn(2);
            await Sql.Scalar(database.Owner, Rows);
            names["{tax-1}"] = $"{await Sql.Scalar(database.Owner, "SELECT PostingId FROM core.Withholding WHERE InterestPaymentId = 1")}";
            return new Taxed(database, names);
        }

        /// <summary>
        /// The tax data of the four customers, and the withholdings of the three interest payments with their postings, as the pay step writes them. The accrual of
        /// that date is of the balance after the tax, which earns a ten-thousandth of itself in a day.
        /// </summary>
        private const string Rows =
            """
            DECLARE @books TABLE (AccountId bigint, Tax decimal(19,4));
            INSERT INTO @books VALUES (1, 0.02), (2, 0.05);
            DELETE FROM core.Withholding;
            DELETE FROM core.CustomerTaxData;
            INSERT INTO core.CustomerTaxData (CustomerNumber, TaxDataNumber, HoldsFrom, TaxNumber, ChosenRate, Exempt, SetOn, SetBy, SetAt, RequestId) VALUES
                (N'C100001', 1, '2027-03-31', N'49091850', 17.5, 0, '2027-03-31', N'local', '2027-03-31T02:00:00+00:00', N'td-1'),
                (N'C100003', 1, '2027-03-31', N'49091850', NULL, 1, '2027-03-31', N'local', '2027-03-31T02:00:00+00:00', N'td-3'),
                (N'C100004', 1, '2027-03-31', N'49091850', NULL, 1, '2027-03-31', N'local', '2027-03-31T02:00:00+00:00', N'td-4');
            INSERT INTO core.Posting (PostingReference, PostingKind, BookingDate, ValueDate, RecordedAt, AskedBy)
                SELECT CONCAT(N'INT-TAX-2027-04-01-', AccountId), N'tax', '2027-04-01', '2027-04-01', '2027-04-01T02:00:00+00:00', N'eod' FROM @books;
            INSERT INTO core.PostingLine (PostingId, Place, GlAccountId, HasSubledger, Currency, Side, Amount, AccountId, LineNumber)
                SELECT posting.PostingId, 1, gl.GlAccountId, 1, 'NZD', N'debit', books.Tax, books.AccountId, 3 FROM @books AS books
                INNER JOIN core.Posting AS posting ON posting.PostingReference = CONCAT(N'INT-TAX-2027-04-01-', books.AccountId)
                INNER JOIN core.Account AS account ON account.AccountId = books.AccountId
                INNER JOIN core.GlAccount AS gl ON gl.GlAccountNumber = account.GlAccountNumber;
            INSERT INTO core.PostingLine (PostingId, Place, GlAccountId, HasSubledger, Currency, Side, Amount)
                SELECT posting.PostingId, 2, gl.GlAccountId, 0, 'NZD', N'credit', books.Tax FROM @books AS books
                INNER JOIN core.Posting AS posting ON posting.PostingReference = CONCAT(N'INT-TAX-2027-04-01-', books.AccountId)
                INNER JOIN core.Account AS account ON account.AccountId = books.AccountId
                INNER JOIN core.Product AS product ON product.ProductCode = account.ProductCode
                INNER JOIN core.GlAccount AS gl ON gl.GlAccountNumber = product.TaxPayableGlAccountNumber;
            INSERT INTO core.Withholding (InterestPaymentId, AccountId, Currency, CustomerNumber, TaxDataNumber, Treatment, Rate, Amount, PostingId)
                SELECT payment.InterestPaymentId, payment.AccountId, 'NZD', CONCAT(N'C10000', payment.AccountId), IIF(payment.AccountId = 2, NULL, 1),
                    CHOOSE(payment.AccountId, N'chosenRate', N'noTaxNumber', N'exempt'), CHOOSE(payment.AccountId, 17.5, 45, NULL), ISNULL(books.Tax, 0), posting.PostingId
                FROM core.InterestPayment AS payment
                LEFT JOIN @books AS books ON books.AccountId = payment.AccountId
                LEFT JOIN core.Posting AS posting ON posting.PostingReference = CONCAT(N'INT-TAX-2027-04-01-', payment.AccountId);
            UPDATE accrual SET Balance = accrual.Balance - books.Tax, Amount = accrual.Amount - books.Tax * 0.0001 FROM core.Accrual AS accrual
                INNER JOIN @books AS books ON books.AccountId = accrual.AccountId WHERE accrual.BusinessDate = '2027-04-01';
            UPDATE interest SET Amount = interest.Amount - books.Tax * 0.0001 FROM core.AccruedInterest AS interest INNER JOIN @books AS books ON books.AccountId = interest.AccountId;
            """;

        /// <summary>The text, with what the fixture made in place of the names.</summary>
        public string Named(string text) => Names.Aggregate(text, (all, name) => all.Replace(name.Key, name.Value, StringComparison.Ordinal));

        public ValueTask DisposeAsync() => Database.DisposeAsync();
    }
}
