using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>
/// CL7 R24 and CL4 R16: the check finds each way in which the subledger is not whole. The tests write the postings and move the balance rows
/// themselves, as the owner login, into a database of their own: the use cases would write none of the wrong ones.
/// </summary>
public sealed class SubledgerBooksTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");

    private const string Paid = "100: cash > deposits first 1";

    /// <summary>
    /// Each posting is its amount, and the posting that it reverses if it does, by its number; and then its two lines, each as its GL
    /// account and the account and the line number if it names one. The first is a debit before a &gt; and a credit before a &lt;. Each
    /// balance is the account, its kept balance and its last line number, or that it has none. The accounts first, second, spent and idle
    /// stand under deposits, and dollars under deposits-usd. What is expected is every line that the check gives.
    /// </summary>
    private static IEnumerable<TestCaseData> Books()
    {
        yield return Case(
            "Whole books",
            [Paid, "30: deposits first 2 > cash", "20: deposits first 3 > deposits second 1", "80: cash > deposits spent 1", "80: deposits spent 2 > cash", "80 4: cash < deposits spent 3", "5: cash-usd > deposits-usd dollars 1"],
            ["first 50 3", "second 20 1", "spent -80 3", "dollars 5 1"]);
        yield return Case("An account with no balance row", [], ["first none"], "the account {first}: it has no balance row.");
        yield return Case(
            "A line of an account that nobody opened",
            ["100: cash > deposits 7001 1"],
            [],
            "the account with the id 7001: 1 lines name it, and there is no such account.",
            "the GL account {deposits}: its balance is 100, and the kept balances under it add up to 0.");
        yield return Case(
            "A line against another liability than its account stands under",
            ["100: cash > savings first 1"],
            ["first 100 1"],
            "the account {first}: its line 1 is against the GL account {savings}, and it stands under {deposits}.",
            "the GL account {deposits}: its balance is 0, and the kept balances under it add up to 100.",
            "the GL account {savings}: its balance is 100, and the kept balances under it add up to 0.");
        yield return Case(
            "Lines with a line number left out",
            ["60: cash > deposits first 1", "40: cash > deposits first 3"],
            ["first 100 2"],
            "the account {first}: its line numbers are 1, 3.");
        yield return Case(
            "A last line number that is not the number of the lines",
            [Paid, "10: cash > deposits first 2"],
            ["first 110 3"],
            "the account {first}: its last line number is 3, and 2 lines name it.");
        yield return Case(
            "A kept balance that is not the sum of the lines",
            [Paid],
            ["first 100.01 1"],
            "the account {first}: its kept balance is 100.01, and its lines add up to 100.",
            "the GL account {deposits}: its balance is 100, and the kept balances under it add up to 100.01.");
    }

    private static TestCaseData Case(string name, string[] postings, string[] balances, params string[] expected) => new TestCaseData(postings, balances, expected).SetName(name);

    [TestCaseSource(nameof(Books))]
    public async Task The_check_names_the_account_or_the_GL_account_that_is_wrong(string[] postings, string[] balances, string[] expected)
    {
        await using var database = await OfTwoCurrencies();
        var names = new Dictionary<string, string>
        {
            ["cash"] = (await database.OpenGlAccount(GlAccountType.Asset, Nzd)).Value,
            ["cash-usd"] = (await database.OpenGlAccount(GlAccountType.Asset, Usd)).Value,
            ["savings"] = (await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true)).Value,
        };
        var (deposits, inUsd) = (await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true), await database.OpenGlAccount(GlAccountType.Liability, Usd, hasSubledger: true));
        (names["deposits"], names["deposits-usd"]) = (deposits.Value, inUsd.Value);
        foreach (var account in new[] { "first", "second", "spent", "idle" })
        {
            names[account] = (await database.OpenAccount(Nzd, under: deposits)).Value;
        }

        names["dollars"] = (await database.OpenAccount(Usd, under: inUsd)).Value;
        for (var n = 0; n < postings.Length; n++)
        {
            await Write(database, names, $"P-{n + 1}", postings[n]);
        }

        foreach (var balance in balances.Select(balance => balance.Split(' ')))
        {
            var its = $"WHERE AccountId = (SELECT AccountId FROM core.Account WHERE AccountNumber = N'{names[balance[0]]}')";
            await Sql.Scalar(
                database.Owner,
                balance[1] == "none" ? $"DELETE FROM core.AccountBalance {its}" : $"UPDATE core.AccountBalance SET KeptBalance = {balance[1]}, LastLineNumber = {balance[2]} {its}");
        }

        var problems = await SubledgerBooks.Problems(database);

        Assert.That(problems, Is.EquivalentTo(expected.Select(line => names.Aggregate(line, (text, name) => text.Replace($"{{{name.Key}}}", name.Value, StringComparison.Ordinal)))));
        Assert.That(await LedgerBooks.Problems(database), Is.Empty, "the check of the ledger sees nothing of it");
    }

    [TestCase("2027-03-01", "the account {0}: its line 1 counts from 2027-03-01, and it was opened on 2027-03-02.")]
    [TestCase("2027-03-02")]
    public async Task A_line_that_counts_from_a_day_before_its_account_was_opened_is_found(string valueDate, params string[] expected)
    {
        await using var database = await OfTwoCurrencies();
        await database.MoveTheBusinessDateOn(1);
        var (cash, deposits) = (await database.OpenGlAccount(GlAccountType.Asset, Nzd), await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true));
        var account = (await database.OpenAccount(Nzd, under: deposits)).Value;
        var names = new Dictionary<string, string> { ["cash"] = cash.Value, ["deposits"] = deposits.Value, ["first"] = account };

        await Write(database, names, "P-1", Paid, bookingDate: "2027-03-02", valueDate);
        await Sql.Scalar(database.Owner, "UPDATE core.AccountBalance SET KeptBalance = 100, LastLineNumber = 1");

        Assert.That(await SubledgerBooks.Problems(database), Is.EqualTo(expected.Select(line => line.Replace("{0}", account, StringComparison.Ordinal))));
        Assert.That(await LedgerBooks.Problems(database), Is.Empty, "the check of the ledger sees nothing of it");
    }

    [Test]
    public async Task What_the_use_cases_leave_is_whole()
    {
        await using var database = await OfTwoCurrencies();
        var (postings, reversing, _, by) = UseCases(database);
        var (cash, savings) = (await database.OpenGlAccount(GlAccountType.Asset, Nzd), await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true));
        await database.OpenAccount(Nzd);
        await database.OpenAccountWith(Money.Of(5m, Usd));
        var (first, second) = (await database.OpenAccountWith(Money.Of(100m, Nzd)), await database.OpenAccount(Nzd, under: savings));

        await Posted(postings.Transfer(LedgerFixtures.PostingReference(), first, second, Money.Of(40m, Nzd), null, null, by, CancellationToken.None));
        var credit = await Posted(postings.Credit(LedgerFixtures.PostingReference(), second, Money.Of(100m, Nzd), cash, null, null, by, CancellationToken.None));
        await Posted(postings.Debit(LedgerFixtures.PostingReference(), second, Money.Of(140m, Nzd), cash, null, null, by, CancellationToken.None));
        await Posted(reversing.Reverse(LedgerFixtures.PostingReference(), credit.PostingId, null, by, CancellationToken.None));

        Assert.That((await new AccountReading(AccountsStore.Contexts(database.Core)).Read(second, CancellationToken.None))?.Balance.Kept, Is.EqualTo(Money.Of(-100m, Nzd)));
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
    }

    /// <summary>CL4 R16: with back-dated postings of every use case, one of which left a balance below zero on a day that has passed.</summary>
    [Test]
    public async Task What_back_dated_postings_leave_is_whole()
    {
        await using var database = await OfTwoCurrencies();
        var (postings, reversing, glPostings, by) = UseCases(database);
        var (first, today) = (BusinessDate.Of(2027, 3, 1), BusinessDate.Of(2027, 3, 4));
        var (cash, capital) = (await database.OpenGlAccount(GlAccountType.Asset, Nzd), await database.OpenGlAccount(GlAccountType.Equity, Nzd));
        var (one, other) = (await database.OpenAccount(Nzd), await database.OpenAccount(Nzd));
        await database.MoveTheBusinessDateOn(3);

        var credit = await Posted(postings.Credit(LedgerFixtures.PostingReference(), one, Money.Of(100m, Nzd), cash, first.AddDays(2), null, by, CancellationToken.None));
        var debit = await Posted(postings.Debit(LedgerFixtures.PostingReference(), one, Money.Of(30m, Nzd), cash, first, null, by, CancellationToken.None));
        await Posted(postings.Transfer(LedgerFixtures.PostingReference(), one, other, Money.Of(40m, Nzd), first.AddDays(1), null, by, CancellationToken.None));
        PostingLine[] lines = [PostingLine.Of(cash, Side.Debit, Money.Of(1m, Nzd)), PostingLine.Of(capital, Side.Credit, Money.Of(1m, Nzd))];
        var gl = await glPostings.Post(LedgerFixtures.PostingReference(), lines, first, null, by, CancellationToken.None);
        await database.MoveTheBusinessDateOn(1);
        var reversal = await Posted(reversing.Reverse(LedgerFixtures.PostingReference(), debit.PostingId, null, by, CancellationToken.None));

        Assert.That((credit.BookingDate, credit.ValueDate), Is.EqualTo((today, first.AddDays(2))));
        Assert.That((debit.BookingDate, debit.ValueDate), Is.EqualTo((today, first)));
        Assert.That(gl, Is.InstanceOf<GlPostingOutcome.Answered>().With.Property(nameof(GlPostingOutcome.Answered.Outcome)).InstanceOf<PostingOutcome.Posted>());
        Assert.That((reversal.BookingDate, reversal.ValueDate), Is.EqualTo((today.AddDays(1), first)));
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
    }

    [Test]
    public async Task A_line_that_the_engine_was_given_for_an_account_of_the_tests_own_making_is_found()
    {
        await using var database = await OfTwoCurrencies();
        var (cash, deposits) = (await database.OpenGlAccount(GlAccountType.Asset, Nzd), await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true));
        var engine = new PostingEngine(new BusinessDateTaking(new BankCalendar(FirstBusinessDate.Zone, EodStartTime.Midnight), TimeProvider.System), TimeProvider.System);
        PostingLine[] lines =
        [
            PostingLine.Of(cash, Side.Debit, Money.Of(1m, Nzd)), PostingLine.Of(deposits, Side.Credit, Money.Of(1m, Nzd), AccountId.Of(7001), LineNumber.Of(1)),
        ];
        await LedgerStore.Transactions(database.Core).RecordOnce(
            (transaction, token) => engine.Post(transaction, new PostingAsked(LedgerFixtures.PostingReference(), PostingKind.Movement, ValueDate: null, AskedBy.Of("local"), null, lines), token),
            CancellationToken.None);

        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Has.Some.Contains("7001"));
    }

    private static (AccountPostings Postings, PostingReversing Reversing, GlPostings GlPostings, AskedBy By) UseCases(TestDatabase database)
    {
        var (transactions, taking) = (LedgerStore.Transactions(database.Core), new BusinessDateTaking(new BankCalendar(FirstBusinessDate.Zone, EodStartTime.Midnight), TimeProvider.System));
        var (engine, reading) = (new PostingEngine(taking, TimeProvider.System), new PostingReading(LedgerStore.Contexts(database.Core)));
        return (
            new AccountPostings(transactions, taking, engine, reading, NullLogger<AccountPostings>.Instance),
            new PostingReversing(transactions, taking, engine, reading, NullLogger<PostingReversing>.Instance),
            new GlPostings(transactions, engine, NullLogger<GlPostings>.Instance),
            AskedBy.Of("local"));
    }

    private static async Task<AccountPostingOutcome.Posted> Posted(Task<AccountPostingOutcome> asked)
    {
        var outcome = await asked;
        Assert.That(outcome, Is.InstanceOf<AccountPostingOutcome.Posted>());
        return (AccountPostingOutcome.Posted)outcome;
    }

    private static Task<TestDatabase> OfTwoCurrencies() =>
        TestRun.FreshDatabase(first: new FirstBusinessDate(BusinessDate.Of(2027, 3, 1), CalendarMode.FastForward), currencies: [Nzd, Usd]);

    private static async Task Write(
        TestDatabase database, Dictionary<string, string> names, string reference, string posting, string bookingDate = "2027-03-01", string valueDate = "2027-03-01")
    {
        var (head, body) = (posting.Split(": ")[0].Split(' '), posting.Split(": ")[1]);
        var debitFirst = body.Contains(" > ", StringComparison.Ordinal);
        await Sql.Scalar(
            database.Owner,
            "INSERT INTO core.Posting (PostingReference, PostingKind, BookingDate, ValueDate, RecordedAt, AskedBy, Narrative, ReversesPostingId) " +
            $"VALUES (N'{reference}', N'movement', '{bookingDate}', '{valueDate}', '2027-03-01T02:00:00+00:00', N'test', NULL, {(head.Length > 1 ? Id($"P-{head[1]}") : "NULL")})");
        foreach (var (place, line) in body.Split(debitFirst ? " > " : " < ").Select((line, at) => (at + 1, line.Split(' '))))
        {
            var account = line.Length == 1 ? "NULL" : names.TryGetValue(line[1], out var number) ? $"(SELECT AccountId FROM core.Account WHERE AccountNumber = N'{number}')" : line[1];
            await Sql.Scalar(
                database.Owner,
                "INSERT INTO core.PostingLine (PostingId, Place, GlAccountId, Side, Amount, Currency, HasSubledger, AccountId, LineNumber) " +
                $"SELECT {Id(reference)}, {place}, GlAccountId, N'{((place == 1) == debitFirst ? "debit" : "credit")}', {head[0]}, Currency, HasSubledger, {account}, {(line.Length == 1 ? "NULL" : line[2])} " +
                $"FROM core.GlAccount WHERE GlAccountNumber = N'{names[line[0]]}'");
        }
    }

    private static string Id(string reference) => $"(SELECT PostingId FROM core.Posting WHERE PostingReference = N'{reference}')";
}
