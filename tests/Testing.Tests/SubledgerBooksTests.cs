using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>
/// CL7 R24: the check finds each way in which the subledger is not whole. The tests write the postings and move the balance rows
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
        await using var database = await TestRun.FreshDatabase(first: new FirstBusinessDate(BusinessDate.Of(2027, 3, 1), CalendarMode.FastForward), currencies: [Nzd, Usd]);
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

    private static async Task Write(TestDatabase database, Dictionary<string, string> names, string reference, string posting)
    {
        var (head, body) = (posting.Split(": ")[0].Split(' '), posting.Split(": ")[1]);
        var debitFirst = body.Contains(" > ", StringComparison.Ordinal);
        await Sql.Scalar(
            database.Owner,
            "INSERT INTO core.Posting (PostingReference, PostingKind, BookingDate, ValueDate, RecordedAt, AskedBy, Narrative, ReversesPostingId) " +
            $"VALUES (N'{reference}', N'movement', '2027-03-01', '2027-03-01', '2027-03-01T02:00:00+00:00', N'test', NULL, {(head.Length > 1 ? Id($"P-{head[1]}") : "NULL")})");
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
