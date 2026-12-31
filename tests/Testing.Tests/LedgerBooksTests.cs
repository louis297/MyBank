using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>
/// CL3 R28, CL4 R16, CL6 R18 and MG3 R34: the check finds each way in which the books are not whole. The tests write the postings themselves, as the owner login,
/// into a database of their own: the engine would write none of the wrong ones.
/// </summary>
[Parallelizable(ParallelScope.Children)]
public sealed class LedgerBooksTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");

    private const string Two = "1 cash debit 100, 2 capital credit 100";
    private const string TwoBack = "1 cash credit 100, 2 capital debit 100";

    [Test]
    public async Task A_ledger_with_no_posting_has_nothing_wrong()
    {
        await using var database = await TestRun.FreshDatabase();

        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
    }

    /// <summary>
    /// The chart was made on 2027-03-01, and the business date is 2027-03-02. Each posting is its reference, the posting that it reverses, its booking date
    /// and its value date, and its lines, each as its place, its GL account, its side, its amount, and its account if it names one.
    /// </summary>
    private static IEnumerable<TestCaseData> Books()
    {
        yield return Case("Whole books", null, null,
            $"A 01 01: {Two}",
            "B 01 01: 1 cash debit 100, 2 capital credit 100, 3 cash-usd debit 5, 4 capital-usd credit 5",
            "C 01 01: 1 cash debit 100, 2 deposits credit 100 7001",
            $"D>A 02 01: {TwoBack}",
            "E 02 01: 1 cash debit 100, 2 capital credit 60, 3 capital credit 40");
        yield return Case("A posting with one line", "A", "1 lines", "A 01 01: 1 cash debit 100");
        yield return Case("A posting that does not balance in one currency", "A", "USD", "A 01 01: 1 cash debit 100, 2 capital credit 100, 3 cash-usd debit 5, 4 capital-usd credit 6");
        yield return Case("A posting with a place left out", "A", "1, 3", "A 01 01: 1 cash debit 100, 3 capital credit 100");
        yield return Case("A posting that was booked before the first business date", "A", "2027-02-28", $"A 28 28: {Two}");
        yield return Case("A posting that was booked after the business date", "A", "2027-03-03", $"A 03 03: {Two}");
        yield return Case("A posting that counts from before the first business date", "A", "its value date 2027-02-28 is before the first business date 2027-03-01", $"A 01 28: {Two}");
        yield return Case("A reversal of a reversal", "C", "is a reversal", $"A 01 01: {Two}", $"B>A 01 01: {TwoBack}", $"C>B 01 01: {Two}");
        yield return Case("A reversal with a side that is not exchanged", "B", "sides exchanged",
            "A 01 01: 1 cash debit 100, 2 capital credit 100, 3 cash debit 7, 4 cash credit 7", "B>A 01 01: 1 cash credit 100, 2 capital debit 100, 3 cash debit 7, 4 cash credit 7");
        yield return Case("A reversal with another amount", "B", "sides exchanged", $"A 01 01: {Two}", "B>A 01 01: 1 cash credit 99, 2 capital debit 99");
        yield return Case("A reversal with one line fewer", "B", "sides exchanged",
            "A 01 01: 1 cash debit 100, 2 capital credit 60, 3 capital credit 40", "B>A 01 01: 1 cash credit 100, 2 capital debit 100");
        yield return Case("A reversal with another value date", "B", "2027-03-02", $"A 01 01: {Two}", $"B>A 02 02: {TwoBack}");
        yield return Case("A reversal of another kind", "B", "interest", $"A 01 01: {Two}", $"B>A 01 01 interest: {TwoBack}");
    }

    private static TestCaseData Case(string name, string? wrong, string? found, params string[] postings) => new TestCaseData(postings, wrong, found).SetName(name);

    [TestCaseSource(nameof(Books))]
    public async Task The_check_names_the_posting_that_is_wrong(string[] postings, string? wrong, string? found)
    {
        await using var database = await With(postings);

        var problems = await LedgerBooks.Problems(database);

        Assert.That(problems, wrong is null ? Is.Empty : Is.Not.Empty.And.All.Contains($"({wrong}):").And.Some.Contains(found!));
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), found == "interest" ? Has.One.Items : Is.Empty);
    }

    /// <summary>MG3 R34. The postings are written as above. None is of an account that is there: what an opening posting is to its account is for the check of the subledger.</summary>
    private static IEnumerable<TestCaseData> Openings()
    {
        const string ofAnAccount = "1 cash debit 100, 2 deposits credit 100 7001";
        yield return Case("Whole books of what was taken on", null, null,
            $"OPN-000001-A-7001 01 01 opening: {ofAnAccount}",
            $"OPN-000001-G-1010-NZD 01 01 opening: {Two}",
            $"OPN-999999-G-1010-NZD 02 02 opening: {TwoBack}",
            $"OPN-000001-I-7001 01 01 accrual: {Two}, 3 cash-usd debit 5, 4 capital-usd credit 5");
        yield return Case("An opening posting with three lines", "OPN-000001-G-1", "it is an opening posting, and has 3 lines",
            "OPN-000001-G-1 01 01 opening: 1 cash debit 100, 2 capital credit 60, 3 capital credit 40");
        yield return Case("An opening posting that counts from another day", "OPN-000001-G-1", "its value date 2027-03-01 is not its booking date 2027-03-02", $"OPN-000001-G-1 02 01 opening: {Two}");
        yield return Case("An opening posting of two accounts", "OPN-000001-A-7001", "names 2 accounts",
            "OPN-000001-A-7001 01 01 opening: 1 deposits debit 100 7002, 2 deposits credit 100 7001");
        yield return Case("An opening posting that is reversed", "OPN-000001-G-1", "it is an opening posting, and the posting 2 (OPN-000001-G-2) reverses it",
            $"OPN-000001-G-1 01 01 opening: {Two}", $"OPN-000001-G-2>OPN-000001-G-1 01 01 opening: {TwoBack}");
        yield return Case("An opening posting that reverses one", "OPN-000001-G-2", "it is an opening posting, and reverses the posting 1 (OPN-000001-G-1)",
            $"OPN-000001-G-1 01 01 opening: {Two}", $"OPN-000001-G-2>OPN-000001-G-1 01 01 opening: {TwoBack}");
        foreach (var reference in new[]
        {
            "OP-1", "OPN-1-A-7001", "OPN-000000-A-7001", "OPN-000001-A-07001", "OPN-000001-A-12345678901234567", "OPN-000001-A-1010-NZD", "OPN-000001-B-7001", "OPN-000001-I-7001",
            "OPN-000001-G-ABCDEFGHIJ-1234567890",
        })
        {
            yield return Case($"An opening posting under {reference}", reference, "its reference is not one of an opening posting", $"{reference} 01 01 opening: {ofAnAccount}");
        }

        yield return Case("A movement under a reference of a taking on", "OPN-000001-A-7001", "it is no opening posting, and has a reference of a taking on", $"OPN-000001-A-7001 01 01: {ofAnAccount}");
        yield return Case("An accrual under a reference of an account that was taken on", "OPN-000001-A-7001", "has a reference of a taking on", $"OPN-000001-A-7001 01 01 accrual: {Two}");
        yield return Case("A movement under a reference of a page", "OPN-000001-I-7001", "has a reference of a taking on", $"OPN-000001-I-7001 01 01: {Two}");
    }

    [TestCaseSource(nameof(Openings))]
    public async Task The_check_names_the_posting_of_a_taking_on_that_is_wrong(string[] postings, string? wrong, string? found)
    {
        await using var database = await With(postings);

        var problems = await LedgerBooks.Problems(database);

        // Of a reversal of an opening posting both postings are wrong, each for its own reason.
        var ofThis = found is null ? problems : [.. problems.Where(problem => problem.Contains(found, StringComparison.Ordinal))];
        Assert.That(ofThis, wrong is null ? Is.Empty : Has.One.Items.And.All.Contains($"({wrong}): "), string.Join('\n', problems));
        Assert.That(problems, Has.Count.EqualTo(wrong is null ? 0 : found!.Contains("revers", StringComparison.Ordinal) ? 2 : 1));
    }

    /// <summary>A database of the test's own, on 2027-03-02, with a chart and these postings.</summary>
    private static async Task<TestDatabase> With(string[] postings)
    {
        var database = await TestRun.FreshDatabase(first: new FirstBusinessDate(BusinessDate.Of(2027, 3, 1), CalendarMode.FastForward), currencies: [Nzd, Usd]);
        var chart = new Dictionary<string, GlAccountNumber>
        {
            ["cash"] = await database.OpenGlAccount(GlAccountType.Asset, Nzd),
            ["capital"] = await database.OpenGlAccount(GlAccountType.Equity, Nzd),
            ["deposits"] = await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true),
            ["cash-usd"] = await database.OpenGlAccount(GlAccountType.Asset, Usd),
            ["capital-usd"] = await database.OpenGlAccount(GlAccountType.Equity, Usd),
        };
        await database.MoveTheBusinessDateOn(1);
        foreach (var posting in postings)
        {
            await Write(database, chart, posting);
        }

        return database;
    }

    [Test]
    public async Task A_GL_account_that_was_opened_later_than_its_currency_was_kept_is_posted_to_from_then_on()
    {
        await using var database = await InFastForward();
        var cash = await database.OpenGlAccount(GlAccountType.Asset, Nzd);
        await database.MoveTheBusinessDateOn(1);
        var chart = new Dictionary<string, GlAccountNumber> { ["cash"] = cash, ["capital"] = await database.OpenGlAccount(GlAccountType.Equity, Nzd) };

        await Write(database, chart, $"A 02 02: {Two}");
        await Write(database, chart, $"B 02 01: {Two}");

        Assert.That(await LedgerBooks.Problems(database), Is.Empty, "a posting may count from before the opening of its GL accounts");
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
    }

    [Test]
    public async Task A_GL_account_that_was_opened_before_its_currency_was_kept_is_named()
    {
        await using var database = await InFastForward();
        var cash = await database.OpenGlAccount(GlAccountType.Asset, Nzd);
        await Sql.Scalar(database.Owner, "UPDATE core.LedgerCurrency SET KeptOn = '2027-03-02' WHERE Currency = 'NZD'");

        Assert.That(await LedgerBooks.Problems(database), Is.EqualTo(new[] { $"the GL account {cash}: it was opened on 2027-03-01, and NZD is kept since 2027-03-02." }));

        await Sql.Scalar(database.Owner, "UPDATE core.LedgerCurrency SET KeptOn = '2027-03-01' WHERE Currency = 'NZD'");
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
    }

    [Test]
    public async Task A_posting_that_was_booked_before_its_GL_account_was_opened_is_named_with_the_GL_account()
    {
        await using var database = await InFastForward();
        var cash = await database.OpenGlAccount(GlAccountType.Asset, Nzd);
        await database.MoveTheBusinessDateOn(1);
        var capital = await database.OpenGlAccount(GlAccountType.Equity, Nzd);
        await Write(database, new Dictionary<string, GlAccountNumber> { ["cash"] = cash, ["capital"] = capital }, "A 01 01: 1 cash debit 100, 2 capital credit 60, 3 capital credit 40");

        Assert.That(
            await LedgerBooks.Problems(database),
            Has.One.Items.And.All.EndsWith($"(A): its booking date 2027-03-01 is before 2027-03-02, on which the GL account {capital} was opened."));

        await Sql.Scalar(database.Owner, "UPDATE core.GlAccount SET OpenedOn = '2027-03-01'");
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
    }

    private static Task<TestDatabase> InFastForward() =>
        TestRun.FreshDatabase(first: new FirstBusinessDate(BusinessDate.Of(2027, 3, 1), CalendarMode.FastForward), currencies: [Nzd]);

    private static async Task Write(TestDatabase database, Dictionary<string, GlAccountNumber> chart, string posting)
    {
        var (head, lines) = (posting.Split(": ")[0].Split(' '), posting.Split(": ")[1].Split(", "));
        var names = head[0].Split('>');
        await Sql.Scalar(
            database.Owner,
            "INSERT INTO core.Posting (PostingReference, PostingKind, BookingDate, ValueDate, RecordedAt, AskedBy, Narrative, ReversesPostingId) " +
            $"VALUES (N'{names[0]}', N'{(head.Length > 3 ? head[3] : "movement")}', '{Date(head[1])}', '{Date(head[2])}', '2027-03-01T02:00:00+00:00', N'test', NULL, " +
            $"{(names.Length > 1 ? Id(names[1]) : "NULL")})");
        foreach (var line in lines.Select(line => line.Split(' ')))
        {
            var account = line.Length > 4 ? line[4] : null;
            await Sql.Scalar(
                database.Owner,
                "INSERT INTO core.PostingLine (PostingId, Place, GlAccountId, Side, Amount, Currency, HasSubledger, AccountId, LineNumber) " +
                $"SELECT {Id(names[0])}, {line[0]}, GlAccountId, N'{line[2]}', {line[3]}, Currency, HasSubledger, {account ?? "NULL"}, {(account is null ? "NULL" : "1")} " +
                $"FROM core.GlAccount WHERE GlAccountNumber = N'{chart[line[1]]}'");
        }
    }

    /// <summary>A day of March 2027, but for the 28th, which is of February.</summary>
    private static string Date(string day) => day == "28" ? "2027-02-28" : $"2027-03-{day}";

    private static string Id(string reference) => $"(SELECT PostingId FROM core.Posting WHERE PostingReference = N'{reference}')";
}
