using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>
/// PE6 R31: the check follows interest adjustments, their days and interest write-offs, and finds each way in which they are not whole. The tests write these rows
/// themselves, the right ones and the wrong ones, as the owner login, into a database of their own.
/// </summary>
[Parallelizable(ParallelScope.Children)]
public sealed class InterestBooksAdjustmentTests
{
    private const string At = "'2027-04-03T02:00:00+00:00'";

    private static readonly Currency Nzd = Currency.FromCode("NZD");

    /// <summary>The last day of a month, so that the second close pays what the first accrued.</summary>
    private static readonly FirstBusinessDate First = new(BusinessDate.Of(2027, 3, 31), CalendarMode.FastForward);

    [Test]
    public async Task Interest_adjustments_and_a_write_off_that_are_right_are_whole()
    {
        await using var its = await Adjusted.Make();

        Assert.That(await InterestBooks.Problems(its.Database), Is.Empty);
        Assert.That(
            await Sql.Scalar(its.Database.Core, "SELECT STRING_AGG(CONCAT(AccountId, ' ', Amount), ', ') WITHIN GROUP (ORDER BY AccountId) FROM core.AccruedInterest"),
            Is.EqualTo("1 0.00000000, 2 0.00000000, 4 0.00000000"));
    }

    /// <summary>
    /// What a test writes into <see cref="Adjusted"/>, whose business date is 2027-04-03, and the lines that the check gives. The account 1 was adjusted below zero
    /// and written off, the account 2 was adjusted above zero and paid, the account 3 runs under a product that pays no interest, and the account 4 holds none.
    /// </summary>
    private static IEnumerable<TestCaseData> Wrong()
    {
        yield return Case(
            "An interest adjustment of an account whose product pays no interest",
            [
                "the account {3}: it has interest adjustments, and no product that names the GL accounts of its interest.",
                "the account {3}: its interest adjustment of 2027-04-02 says the first value date 2027-04-01, and no line of that date has an earlier value date.",
            ],
            Adjustment(3, "2027-04-02", "2027-04-01"));
        yield return Case(
            "An interest adjustment of a date to come",
            [
                "the account {4}: its interest adjustment of 2027-04-04 is of a date to come: the business date is 2027-04-03.",
                "the account {4}: its interest adjustment of 2027-04-04 says the first value date 2027-04-03, and no line of that date has an earlier value date.",
            ],
            Adjustment(4, "2027-04-04", "2027-04-03"));
        yield return Case(
            "An interest adjustment of the date on which the account was closed",
            [
                "the account {4}: its interest adjustment of 2027-04-03 is of no day of the account, which was closed on 2027-04-03.",
                "the account {4}: its interest adjustment of 2027-04-03 has no day of 2027-04-02, of which there is an accrual.",
                "the account {4}: a line with an earlier value date was booked to it on 2027-04-03, and it was closed on 2027-04-03.",
            ],
            [.. Closed4, NothingInAll("2027-04-03", "2027-04-02"), Adjustment(4, "2027-04-03", "2027-04-02")]);
        yield return Case(
            "An interest adjustment from another value date",
            ["the account {1}: its interest adjustment of 2027-04-02 says the first value date 2027-03-30, and that of its lines is 2027-03-31."],
            "UPDATE core.InterestAdjustment SET FirstValueDate = '2027-03-30' WHERE AccountId = 1");
        yield return Case(
            "A back-dated line with no interest adjustment",
            [
                "the account {4}: it has no interest adjustment of 2027-04-02, whose adjustment step ended, and on which a line with an earlier value date was booked to it.",
            ],
            NothingInAll("2027-04-02", "2027-04-01"),
            "IF NOT EXISTS (SELECT 1 FROM core.EodStepBegun WHERE BusinessDate = '2027-04-02' AND Step = N'adjustInterest') " +
            $"BEGIN INSERT INTO core.EodStepBegun (BusinessDate, Step, DateState, BegunAt) VALUES ('2027-04-02', N'adjustInterest', N'closing', {At}); " +
            $"INSERT INTO core.EodStepEnded (EodStepId, Counted, EndedAt) VALUES (SCOPE_IDENTITY(), 2, {At}) END");
        yield return Case(
            "An interest adjustment that lacks a day",
            [
                "the account {1}: its interest adjustment of 2027-04-02 is of -0.2, and its days add up to -0.1.",
                "the account {1}: its interest adjustment of 2027-04-02 has no day of 2027-04-01, of which there is an accrual.",
            ],
            "DELETE FROM core.InterestAdjustmentDay WHERE AccountId = 1 AND AccrualDate = '2027-04-01'");
        yield return Case(
            "An interest adjustment that is not the sum of its days",
            ["the account {1}: its interest adjustment of 2027-04-02 is of -0.2, and its days add up to -0.21."],
            "UPDATE core.InterestAdjustmentDay SET Amount = -0.11 WHERE AccountId = 1 AND AccrualDate = '2027-04-01'");
        yield return Case(
            "Another balance as it was",
            ["the account {1}: its interest adjustment of 2027-04-02 says of 2027-04-01 that the balance as it was is 1000, and the lines add up to 1000.1."],
            "UPDATE core.InterestAdjustmentDay SET BalanceBefore = 1000 WHERE AccountId = 1 AND AccrualDate = '2027-04-01'");
        yield return Case(
            "Another balance as it is",
            ["the account {2}: its interest adjustment of 2027-04-02 says of 2027-03-31 that the balance as it is is 1999, and the lines add up to 2000."],
            "UPDATE core.InterestAdjustmentDay SET BalanceAfter = 1999 WHERE AccountId = 2 AND AccrualDate = '2027-03-31'");
        yield return Case(
            "A day by another rate set than its accrual",
            ["the account {2}: its interest adjustment of 2027-04-02 is by the rate set 2 for 2027-03-31, and the accrual of that day by the rate set 1."],
            "UPDATE core.InterestAdjustmentDay SET RateSetNumber = 2 WHERE AccountId = 2 AND AccrualDate = '2027-03-31'");
        yield return Case(
            "An interest payment of what no interest adjustments say",
            ["the account {2}: its interest payment of 2027-04-03 paid the accrued interest 0.6, and the accruals and interest adjustments before it add up to 0.61."],
            "UPDATE core.InterestAdjustment SET Amount = 0.41 WHERE AccountId = 2",
            "UPDATE core.InterestAdjustmentDay SET Amount = 0.21 WHERE AccountId = 2 AND AccrualDate = '2027-04-01'");
        yield return Case(
            "A write-off that was not rounded so",
            [
                "the account {1}: its interest write-off of 2027-04-03 is of 0.11, and the accrued interest -0.09998 that it wrote off rounds to -0.1.",
                "the account {1}: its interest write-off of 2027-04-03 has a posting that is not that of an interest write-off of 0.11.",
            ],
            "UPDATE core.InterestWriteOff SET Amount = 0.11");
        yield return Case(
            "A write-off of what had not accrued",
            [
                "the account {1}: its interest write-off of 2027-04-03 wrote off the accrued interest -0.104, and the accruals and interest adjustments before it add up to -0.09998.",
            ],
            "UPDATE core.InterestWriteOff SET AccruedInterest = -0.104");
        foreach (var (what, change) in new[]
        {
            ("another kind", "PostingKind = N'movement'"), ("another value date", "ValueDate = '2027-04-02'"), ("another who asked", "AskedBy = N'local'"),
        })
        {
            yield return Case(
                $"A write-off whose posting has {what}",
                ["the account {1}: its interest write-off of 2027-04-03 has a posting that is not that of an interest write-off of 0.1."],
                $"UPDATE core.Posting SET {change} WHERE PostingId = (SELECT PostingId FROM core.InterestWriteOff)");
        }

        yield return Case(
            "A write-off whose posting has its sides exchanged",
            [
                "the account {1}: its interest write-off of 2027-04-03 has a posting that is not that of an interest write-off of 0.1.",
                "the GL account {payable}: it holds -0.2, and the accrued interest under it, rounded, adds up to 0.",
            ],
            "UPDATE core.PostingLine SET Side = IIF(Side = N'debit', N'credit', N'debit') WHERE PostingId = (SELECT PostingId FROM core.InterestWriteOff)");
        yield return Case(
            "An interest payment and a write-off of one date",
            [
                "the account {1}: its interest payment of 2027-04-03 paid the accrued interest 0.1, and the accruals and interest adjustments before it add up to -0.09998.",
                "the account {1}: its interest payment of 2027-04-03 has a posting that is not that of an interest payment of 0.1.",
                "the account {1}: it has an interest payment and an interest write-off of 2027-04-03.",
            ],
            "INSERT INTO core.InterestPayment (AccountId, BusinessDate, Currency, AccruedInterest, Amount, PostingId, OffCycle, PaidBy, PaidAt) " +
            $"VALUES (1, '2027-04-03', 'NZD', 0.1, 0.1, (SELECT MIN(PostingId) FROM core.Posting), 1, N'ana', {At})",
            "INSERT INTO core.Withholding (InterestPaymentId, AccountId, Currency, CustomerNumber, TaxDataNumber, Treatment, Rate, Amount, PostingId) " +
            "SELECT payment.InterestPaymentId, payment.AccountId, 'NZD', account.CustomerNumber, 1, N'exempt', NULL, 0, NULL " +
            "FROM core.InterestPayment AS payment JOIN core.Account AS account ON account.AccountId = payment.AccountId WHERE payment.AccountId = 1 AND payment.BusinessDate = '2027-04-03'");
        yield return Case(
            "A closed account with a back-dated line",
            ["the account {4}: a line with an earlier value date was booked to it on 2027-04-03, and it was closed on 2027-04-03."],
            [.. Closed4, NothingInAll("2027-04-03", "2027-04-02")]);
    }

    private static readonly string[] Closed4 =
    [
        "INSERT INTO core.AccountStateChange (AccountId, FromState, ToState, Reason, ChangedOn, ChangedBy, ChangedAt, RequestId) " +
        $"VALUES (4, N'open', N'closed', N'Test', '2027-04-03', N'local', {At}, N'close-4')",
        "UPDATE core.AccountBalance SET AccountState = N'closed' WHERE AccountId = 4",
    ];

    private static TestCaseData Case(string name, string[] expected, params string[] statements) => new TestCaseData(expected, statements).SetName(name);

    [TestCaseSource(nameof(Wrong))]
    public async Task The_check_names_what_is_wrong(string[] expected, string[] statements)
    {
        await using var its = await Adjusted.Make();
        foreach (var statement in statements)
        {
            await Sql.Scalar(its.Database.Owner, its.Named(statement));
        }

        Assert.That(await InterestBooks.Problems(its.Database), Is.EqualTo(expected.Select(its.Named)));
    }

    /// <summary>An interest adjustment of zero, with no day.</summary>
    private static string Adjustment(int account, string date, string first) =>
        $"INSERT INTO core.InterestAdjustment (AccountId, BusinessDate, Currency, Amount, FirstValueDate) VALUES ({account}, '{date}', 'NZD', 0, '{first}')";

    /// <summary>A posting that debits the account 4 and credits it with 5.00, so that no balance of it moves.</summary>
    private static string NothingInAll(string booked, string value) =>
        "INSERT INTO core.Posting (PostingReference, PostingKind, BookingDate, ValueDate, RecordedAt, AskedBy) " +
        $"VALUES (N'NOTHING-IN-ALL', N'movement', '{booked}', '{value}', {At}, N'local'); " +
        "INSERT INTO core.PostingLine (PostingId, Place, GlAccountId, Side, Amount, Currency, HasSubledger, AccountId, LineNumber) " +
        "SELECT SCOPE_IDENTITY(), its.Place, account.GlAccountId, its.Side, 5, 'NZD', 1, 4, its.Place " +
        "FROM (SELECT gl.GlAccountId FROM core.Account AS its INNER JOIN core.GlAccount AS gl ON gl.GlAccountNumber = its.GlAccountNumber WHERE its.AccountId = 4) AS account " +
        "CROSS JOIN (VALUES (1, N'debit'), (2, N'credit')) AS its (Place, Side)";

    /// <summary>
    /// A core that has closed 2027-03-31, 2027-04-01 and 2027-04-02, by 3.65 a year. The account 1 held 1,000.00 from the first day and was paid 0.10; the credit was
    /// reversed on 2027-04-02, which took its accrued interest below zero, and on 2027-04-03 that was written off. The account 2 held nothing, was credited 2,000.00
    /// on 2027-04-02 with the value date 2027-03-31, and was paid what that brought it on 2027-04-03. The test wrote the two interest adjustments of 2027-04-02, before
    /// that date closed, and the write-off.
    /// </summary>
    private sealed record Adjusted(TestDatabase Database, IReadOnlyDictionary<string, string> Names) : IAsyncDisposable
    {
        private static readonly BankCalendar Calendar = new(FirstBusinessDate.Zone, EodStartTime.Midnight);

        public static async Task<Adjusted> Make()
        {
            var database = await TestRun.FreshDatabase(first: First, currencies: [Nzd]);
            var cash = await database.OpenGlAccount(GlAccountType.Asset, Nzd);
            var pair = await database.OpenInterestGlAccounts(Nzd);
            var tiers = Tiers.Of([Tier.Of(Money.Zero(Nzd), AnnualRate.Of(3.65m))]);
            var product = await database.OpenProduct(Nzd, dayCount: DayCountWord.Of("actual365"), tiers: tiers, interestGlAccounts: pair);
            var (one, two) = (await database.OpenAccountWith(Money.Of(1000m, Nzd), product, cash), await database.OpenAccount(product));
            var names = new Dictionary<string, string>
            {
                ["{payable}"] = pair.Payable.Value,
                ["{1}"] = one.Value,
                ["{2}"] = two.Value,
                ["{3}"] = (await database.OpenAccount(Nzd)).Value,
                ["{4}"] = (await database.OpenAccount(product)).Value,
            };
            await database.MoveTheBusinessDateOn(2);

            await Reversed(database, PostingId.Of(1));
            await Credited(database, two, cash);
            await Written(
                database,
                "INSERT INTO core.InterestAdjustment (AccountId, BusinessDate, Currency, Amount, FirstValueDate) VALUES (1, '2027-04-02', 'NZD', -0.2, '2027-03-31'), (2, '2027-04-02', 'NZD', 0.4, '2027-03-31')",
                "INSERT INTO core.InterestAdjustmentDay (AccountId, BusinessDate, AccrualDate, Currency, BalanceBefore, BalanceAfter, RateSetNumber, Amount) VALUES " +
                "(1, '2027-04-02', '2027-03-31', 'NZD', 1000, 0, 1, -0.1), (1, '2027-04-02', '2027-04-01', 'NZD', 1000.1, 0.1, 1, -0.1), " +
                "(2, '2027-04-02', '2027-03-31', 'NZD', 0, 2000, 1, 0.2), (2, '2027-04-02', '2027-04-01', 'NZD', 0, 2000, 1, 0.2)",
                "UPDATE core.AccruedInterest SET Amount = -0.09999 WHERE AccountId = 1",
                "UPDATE core.AccruedInterest SET Amount = 0.4 WHERE AccountId = 2");

            // From 0.10 to -0.10 for the one, and from nothing to 0.40 for the other.
            await Posted(database, "INT-ADJ-2027-04-02-1", "eod", pair, 0.2m);
            await database.MoveTheBusinessDateOn(1);

            await PaidOffCycle(database, two);
            var posting = await Posted(database, "INT-WOF-2027-04-03-1", "ana", pair, 0.1m);
            await Written(
                database,
                "INSERT INTO core.InterestWriteOff (AccountId, BusinessDate, Currency, AccruedInterest, Amount, PostingId, Reason, WrittenOffBy, WrittenOffAt) " +
                $"VALUES (1, '2027-04-03', 'NZD', -0.09998, 0.1, {posting}, N'Test', N'ana', {At})",
                "UPDATE core.AccruedInterest SET Amount = 0 WHERE AccountId = 1");
            return new Adjusted(database, names);
        }

        private static BusinessDateTaking Taking => new(Calendar, TimeProvider.System);

        private static PostingEngine Engine => new(Taking, TimeProvider.System);

        private static PostingReading Postings(TestDatabase database) => new(LedgerStore.Contexts(database.Core));

        private static async Task Written(TestDatabase database, params string[] statements)
        {
            foreach (var statement in statements)
            {
                await Sql.Scalar(database.Owner, statement);
            }
        }

        private static async Task Reversed(TestDatabase database, PostingId posting) => Assert.That(
            await new PostingReversing(LedgerStore.Transactions(database.Core), Taking, Engine, Postings(database), NullLogger<PostingReversing>.Instance).Reverse(
                LedgerFixtures.PostingReference(), posting, null, AskedBy.Of("local"), CancellationToken.None),
            Is.InstanceOf<AccountPostingOutcome.Posted>());

        private static async Task Credited(TestDatabase database, AccountNumber account, GlAccountNumber cash) => Assert.That(
            await new AccountPostings(LedgerStore.Transactions(database.Core), Taking, Engine, Postings(database), NullLogger<AccountPostings>.Instance).Credit(
                LedgerFixtures.PostingReference(), account, Money.Of(2000m, Nzd), cash, First.Date, null, AskedBy.Of("local"), CancellationToken.None),
            Is.InstanceOf<AccountPostingOutcome.Posted>());

        /// <summary>Makes a posting of the kind accrual, which debits the interest expense and credits the interest payable.</summary>
        private static async Task<long> Posted(TestDatabase database, string reference, string askedBy, InterestGlAccounts pair, decimal amount)
        {
            var (money, engine) = (Money.Of(amount, Nzd), Engine);
            var asked = new PostingAsked(
                PostingReference.Of(reference), PostingKind.Accrual, null, AskedBy.Of(askedBy), null, [PostingLine.Of(pair.Expense, Side.Debit, money), PostingLine.Of(pair.Payable, Side.Credit, money)]);
            var run = await LedgerStore.Transactions(database.Core).RecordOnce((transaction, token) => engine.Post(transaction, asked, token), CancellationToken.None);
            return ((PostingOutcome.Posted)((UseCaseOutcome<PostingOutcome>.Done)run).Value).PostingId.Value;
        }

        private static async Task PaidOffCycle(TestDatabase database, AccountNumber account)
        {
            using var meters = new Meters();
            var paying = new PayingOffCycle(
                LedgerStore.Transactions(database.Core),
                Taking,
                new AccountReading(AccountsStore.Contexts(database.Core)),
                new ProductReading(ProductsStore.Contexts(database.Core)),
                new AccountsWithProductsReading(AccountsStore.Contexts(database.Core)),
                new TaxAssessing(new HeldTaxDataReading(InterestStore.Contexts(database.Core)), new NewZealandTaxRule()),
                new BankPostings(Taking, Engine, Postings(database)),
                new BackDatedLinesReading(LedgerStore.Contexts(database.Core)),
                TimeProvider.System,
                meters,
                NullLogger<PayingOffCycle>.Instance);
            Assert.That(await paying.Pay(account, AskedBy.Of("ana"), CancellationToken.None), Is.InstanceOf<PayOffCycleOutcome.Paid>());
        }

        /// <summary>The text, with what the fixture made in place of the names.</summary>
        public string Named(string text) => Names.Aggregate(text, (all, name) => all.Replace(name.Key, name.Value, StringComparison.Ordinal));

        public ValueTask DisposeAsync() => Database.DisposeAsync();
    }
}
