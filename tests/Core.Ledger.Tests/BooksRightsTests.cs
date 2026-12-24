using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Ledger.Tests;

/// <summary>
/// CL3 R3 to R6: what the database keeps of the chart and of postings, whatever the code does. Each test is connected as the module
/// login and writes its rows itself, in a database of its own.
/// </summary>
public sealed class BooksRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const int UniqueIndexBroken = 2601;
    private const string At = "'2027-03-01T02:00:00+00:00'";

    private static readonly Currency Nzd = Currency.FromCode("NZD");

    private TestDatabase? _made;

    private TestDatabase Database => _made ?? throw new InvalidOperationException("The test made no database.");

    [TearDown]
    public async Task LetTheDatabaseGo()
    {
        if (_made is not null)
        {
            await _made.DisposeAsync();
        }
    }

    [Test]
    public async Task The_model_writes_a_row_of_each_table_and_reads_it_back()
    {
        _made = await TestRun.FreshDatabase();
        var date = BusinessDate.Of(2027, 3, 1);
        var at = new DateTimeOffset(2027, 3, 1, 2, 0, 0, TimeSpan.Zero);
        long postingId;
        await using (var context = LedgerStore.Contexts(Database.Core).Create())
        {
            context.Add(new LedgerCurrencyRecord { Currency = Nzd, KeptOn = date, KeptBy = "local", KeptAt = at });
            await context.SaveChangesAsync();
            var cash = new GlAccountRecord
            {
                GlAccountNumber = "1010-NZD", Name = "Settlement (NZD)", GlAccountType = GlAccountType.Asset, Currency = Nzd, HasSubledger = false,
                OpenedOn = date, OpenedBy = "local", OpenedAt = at,
            };
            var deposits = new GlAccountRecord
            {
                GlAccountNumber = "2010-NZD", Name = "Customer deposits (NZD)", GlAccountType = GlAccountType.Liability, Currency = Nzd, HasSubledger = true,
                OpenedOn = date, OpenedBy = "local", OpenedAt = at,
            };
            var posting = new PostingRecord
            {
                PostingReference = "OP-1", PostingKind = PostingKind.Movement, BookingDate = date, ValueDate = date, RecordedAt = at, AskedBy = "local", Narrative = "Paid in",
            };
            context.AddRange(cash, deposits, posting);
            await context.SaveChangesAsync();
            postingId = posting.PostingId;
            context.Add(new PostingLineRecord
            {
                PostingId = postingId, Place = 1, GlAccountId = cash.GlAccountId, Side = Side.Debit, Currency = Nzd, Amount = Money.Of(100m, Nzd), HasSubledger = false,
            });
            context.Add(new PostingLineRecord
            {
                PostingId = postingId, Place = 2, GlAccountId = deposits.GlAccountId, Side = Side.Credit, Currency = Nzd, Amount = Money.Of(100m, Nzd), HasSubledger = true,
                AccountId = 7001, LineNumber = 1,
            });
            await context.SaveChangesAsync();
        }

        Assert.That(await Scalar(Database.Core, "SELECT CONCAT(Currency, ' ', KeptOn, ' ', KeptBy) FROM core.LedgerCurrency"), Is.EqualTo("NZD 2027-03-01 local"));
        Assert.That(await Scalar(Database.Core, "SELECT STRING_AGG(GlAccountType, ' ') WITHIN GROUP (ORDER BY GlAccountId) FROM core.GlAccount"), Is.EqualTo("asset liability"));
        Assert.That(await Scalar(Database.Core, "SELECT CONCAT(PostingKind, ' ', BookingDate, ' ', ValueDate) FROM core.Posting"), Is.EqualTo("movement 2027-03-01 2027-03-01"));
        Assert.That(
            await Scalar(Database.Core, "SELECT STRING_AGG(CONCAT(Side, ' ', Amount, ' ', Currency, ' ', AccountId), '; ') WITHIN GROUP (ORDER BY Place) FROM core.PostingLine"),
            Is.EqualTo("debit 100.0000 NZD ; credit 100.0000 NZD 7001"));

        await using var again = LedgerStore.Contexts(Database.Core).Create();
        var currency = await again.LedgerCurrencies.SingleAsync();
        var account = await again.GlAccounts.SingleAsync(row => row.GlAccountType == GlAccountType.Liability);
        var read = await again.Postings.SingleAsync(row => row.PostingKind == PostingKind.Movement);
        var line = await again.PostingLines.SingleAsync(row => row.Side == Side.Credit);
        Assert.That((currency.Currency, currency.KeptOn, currency.KeptBy, currency.KeptAt), Is.EqualTo((Nzd, date, "local", at)));
        Assert.That((account.GlAccountNumber, account.Name, account.HasSubledger, account.OpenedOn), Is.EqualTo(("2010-NZD", "Customer deposits (NZD)", true, date)));
        Assert.That((read.PostingId, read.PostingReference, read.Narrative, read.ReversesPostingId, read.RecordedAt), Is.EqualTo((postingId, "OP-1", (string?)"Paid in", (long?)null, at)));
        Assert.That((line.Place, line.Amount, line.AccountId, line.LineNumber), Is.EqualTo((2, Money.Of(100m, Nzd), (long?)7001, (long?)1)));
    }

    [Test]
    public async Task Nothing_of_the_chart_and_of_a_posting_is_ever_changed_or_removed()
    {
        _made = await TestRun.FreshDatabase();
        await AChart();
        await Succeeds(Posting("OP-1"));
        await Succeeds(Line("OP-1", 1, "1010-NZD", "debit"));
        await Succeeds(Line("OP-1", 2, "3010-NZD", "credit"));

        foreach (var (table, column) in new[] { ("LedgerCurrency", "KeptBy"), ("GlAccount", "Name"), ("Posting", "Narrative"), ("PostingLine", "Amount") })
        {
            Assert.That(await ErrorOf(Database.Core, $"UPDATE core.{table} SET {column} = {column}"), Is.EqualTo(PermissionDenied), $"update {table}");
            Assert.That(await ErrorOf(Database.Core, $"DELETE FROM core.{table}"), Is.EqualTo(PermissionDenied), $"delete {table}");
        }
    }

    [Test]
    public async Task What_the_chart_does_not_take()
    {
        _made = await TestRun.FreshDatabase();
        await AChart();

        await IsRefused(LedgerCurrency("NZD"), KeyBroken, "a second row for a currency");
        await IsRefused(LedgerCurrency("KWD", keptBy: string.Empty), ConstraintBroken, "a currency that nobody added");
        await IsRefused(GlAccount("1010-JPY", "asset", "JPY"), ConstraintBroken, "a currency that is no ledger currency");
        await IsRefused(GlAccount("1010-NZD", "asset", "NZD"), KeyBroken, "a second GL account with one number");
        await IsRefused(GlAccount(string.Empty, "asset", "NZD"), ConstraintBroken, "no number");
        await IsRefused(GlAccount("1020-NZD", "Asset", "NZD"), ConstraintBroken, "a type in other letters");
        await IsRefused(GlAccount("1020-NZD", "asset", "NZD", hasSubledger: true), ConstraintBroken, "an asset with a subledger");
        await IsRefused(GlAccount("1020-NZD", "asset", "NZD", name: string.Empty), ConstraintBroken, "an empty name");
        await IsRefused(GlAccount("1020-NZD", "asset", "NZD", openedBy: string.Empty), ConstraintBroken, "a GL account that nobody opened");
    }

    [Test]
    public async Task What_a_posting_does_not_take()
    {
        _made = await TestRun.FreshDatabase();
        await Succeeds(Posting("OP-1"));
        await Succeeds(Posting("OP-2", reverses: Id("OP-1")));

        await IsRefused(Posting("OP-1"), KeyBroken, "a second posting under one reference");
        await IsRefused(Posting(string.Empty), ConstraintBroken, "no reference");
        await IsRefused(Posting("OP-3", valueDate: "2027-03-02"), ConstraintBroken, "a value date after the booking date");
        await IsRefused(Posting("OP-3", kind: string.Empty), ConstraintBroken, "no kind");
        await IsRefused(Posting("OP-3", askedBy: string.Empty), ConstraintBroken, "a posting that nobody asked for");
        await IsRefused(Posting("OP-3", narrative: "N''"), ConstraintBroken, "an empty narrative");
        await IsRefused(Posting("OP-3", reverses: Id("OP-1")), UniqueIndexBroken, "a second reversal of one posting");
        await IsRefused(Posting("OP-3", reverses: "999999"), ConstraintBroken, "a reversal of an id above its own, which no posting has");

        // The id that it will get itself. Such a row meets the foreign key, so only the check on the two ids refuses it.
        var own = (long)(await Scalar(Database.Owner, "SELECT CAST(IDENT_CURRENT('core.Posting') AS bigint) + 1"))!;
        await IsRefused(Posting("OP-3", reverses: own.ToString(CultureInfo.InvariantCulture)), ConstraintBroken, "a reversal of itself");

        // An id below its own that no posting has: the inserts that were refused have left gaps.
        await Succeeds(Posting("OP-4"));
        Assert.That(await Scalar(Database.Owner, "SELECT PostingId FROM core.Posting WHERE PostingReference = N'OP-4'"), Is.EqualTo(own + 1), "the id before it was the one that was refused");
        await IsRefused(Posting("OP-5", reverses: $"({Id("OP-4")} - 1)"), ConstraintBroken, "a reversal of an id that no posting has");
    }

    [Test]
    public async Task What_a_line_does_not_take()
    {
        _made = await TestRun.FreshDatabase();
        await AChart();
        await Succeeds(Posting("OP-1"));
        await Succeeds(Line("OP-1", 1, "1010-NZD", "debit"));
        await Succeeds(Line("OP-1", 2, "2010-NZD", "credit", hasSubledger: true, account: "7001", lineNumber: "1"));

        await IsRefused(Line("OP-1", 1, "3010-NZD", "credit"), KeyBroken, "a second line at one place");
        await IsRefused(Line("OP-1", 0, "3010-NZD", "credit"), ConstraintBroken, "the place 0");
        await IsRefused(Line("OP-1", 3, "3010-NZD", "Debit"), ConstraintBroken, "a side in other letters");
        await IsRefused(Line("OP-1", 3, "3010-NZD", "credit", amount: "0"), ConstraintBroken, "an amount of zero");
        await IsRefused(Line("OP-1", 3, "3010-NZD", "credit", amount: "-1"), ConstraintBroken, "an amount below zero");
        await IsRefused(Line("OP-1", 3, "3010-NZD", "credit", currency: "USD"), ConstraintBroken, "a line in USD against a GL account in NZD");
        await IsRefused(Line("OP-1", 3, "2010-NZD", "credit", hasSubledger: true), ConstraintBroken, "no account, where there is a subledger");
        await IsRefused(Line("OP-1", 3, "2010-NZD", "credit", hasSubledger: false), ConstraintBroken, "no account, and it says there is no subledger");
        await IsRefused(Line("OP-1", 3, "3010-NZD", "credit", hasSubledger: false, account: "7001", lineNumber: "2"), ConstraintBroken, "an account, where there is no subledger");
        await IsRefused(Line("OP-1", 3, "3010-NZD", "credit", hasSubledger: true, account: "7001", lineNumber: "2"), ConstraintBroken, "an account, and it says there is a subledger");
        await IsRefused(Line("OP-1", 3, "2010-NZD", "credit", hasSubledger: true, account: "7001"), ConstraintBroken, "an account with no line number");
        await IsRefused(Line("OP-1", 3, "2010-NZD", "credit", hasSubledger: true, lineNumber: "2"), ConstraintBroken, "a line number with no account");
        await IsRefused(Line("OP-1", 3, "2010-NZD", "credit", hasSubledger: true, account: "0", lineNumber: "2"), ConstraintBroken, "an account 0");
        await IsRefused(Line("OP-1", 3, "2010-NZD", "credit", hasSubledger: true, account: "7001", lineNumber: "0"), ConstraintBroken, "a line number 0");
        await IsRefused(
            Line("OP-1", 3, "2010-NZD", "credit", hasSubledger: true, account: "7001", lineNumber: "1"), UniqueIndexBroken, "a second line for one account and one line number");
    }

    [Test]
    public async Task A_posting_kind_that_the_code_does_not_know_fails_when_it_is_read()
    {
        _made = await TestRun.FreshDatabase();
        await Succeeds(Posting("OP-1", kind: "Movement"));
        await using var context = LedgerStore.Contexts(Database.Core).Create();

        await Assert.CatchAsync<InvalidOperationException>(() => context.Postings.SingleAsync());
    }

    [Test]
    public async Task Another_module_does_not_read_a_posting() =>
        Assert.That(await ErrorOf((await TestRun.SharedDatabase()).Channels, "SELECT * FROM core.Posting"), Is.EqualTo(PermissionDenied));

    /// <summary>The ledger currencies NZD and USD, and in NZD cash, deposits with a subledger, and capital.</summary>
    private async Task AChart()
    {
        await Succeeds(LedgerCurrency("NZD"));
        await Succeeds(LedgerCurrency("USD"));
        await Succeeds(GlAccount("1010-NZD", "asset", "NZD"));
        await Succeeds(GlAccount("2010-NZD", "liability", "NZD", hasSubledger: true));
        await Succeeds(GlAccount("3010-NZD", "equity", "NZD"));
    }

    private async Task Succeeds(string statement) => Assert.That(await ErrorOf(Database.Core, statement), Is.Null, statement);

    private async Task IsRefused(string statement, int error, string what) => Assert.That(await ErrorOf(Database.Core, statement), Is.EqualTo(error), what);

    private static string LedgerCurrency(string code, string keptBy = "local") =>
        $"INSERT INTO core.LedgerCurrency (Currency, KeptOn, KeptBy, KeptAt) VALUES ('{code}', '2027-03-01', N'{keptBy}', {At})";

    private static string GlAccount(string number, string type, string currency, bool hasSubledger = false, string name = "A name", string openedBy = "local") =>
        "INSERT INTO core.GlAccount (GlAccountNumber, Name, GlAccountType, Currency, HasSubledger, OpenedOn, OpenedBy, OpenedAt) " +
        $"VALUES (N'{number}', N'{name}', N'{type}', '{currency}', {(hasSubledger ? 1 : 0)}, '2027-03-01', N'{openedBy}', {At})";

    private static string Posting(
        string reference, string kind = "movement", string valueDate = "2027-03-01", string askedBy = "local", string narrative = "NULL", string reverses = "NULL") =>
        "INSERT INTO core.Posting (PostingReference, PostingKind, BookingDate, ValueDate, RecordedAt, AskedBy, Narrative, ReversesPostingId) " +
        $"VALUES (N'{reference}', N'{kind}', '2027-03-01', '{valueDate}', {At}, N'{askedBy}', {narrative}, {reverses})";

    private static string Line(
        string reference, int place, string glAccount, string side, string amount = "100", string currency = "NZD", bool hasSubledger = false, string account = "NULL", string lineNumber = "NULL") =>
        "INSERT INTO core.PostingLine (PostingId, Place, GlAccountId, Side, Amount, Currency, HasSubledger, AccountId, LineNumber) " +
        $"VALUES ({Id(reference)}, {place}, (SELECT GlAccountId FROM core.GlAccount WHERE GlAccountNumber = N'{glAccount}'), N'{side}', {amount}, '{currency}', " +
        $"{(hasSubledger ? 1 : 0)}, {account}, {lineNumber})";

    private static string Id(string reference) => $"(SELECT PostingId FROM core.Posting WHERE PostingReference = N'{reference}')";
}
