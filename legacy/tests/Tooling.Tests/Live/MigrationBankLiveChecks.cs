using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// MG6 R41: the live checks of the migration bank. They run against a Fineract that <c>rebuild migration</c> built, only
/// when <c>MYBANK_LEGACY_TEST_FINERACT</c> holds the address it listens at and <c>MYBANK_LEGACY_TEST_BANK</c> holds
/// <c>migration</c>. Each uses the real client. None writes.
/// </summary>
[FixtureLifeCycle(LifeCycle.SingleInstance)]
public sealed class MigrationBankLiveChecks
{
    /// <summary>
    /// The SHA-256 of the text of the report of the migration bank's baseline (LG5 R19). A change to the tooling that
    /// moves it has changed that baseline or the form, and changes it here in the same commit.
    /// </summary>
    public const string Baseline = "d8cb86f297d6ed0ab337b4e1996a9de2fcb9b697cb39944765269707f1b66f54";

    private static readonly BankInput Input = BankInput.Migration;
    private static readonly DateOnly Last = Stretch.Of(BankInput.Migration)!.Last;
    private static readonly DateOnly December = new(2026, 12, 1);

    private SocketsHttpHandler _network = null!;
    private FineractClient _client = null!;
    private Dictionary<string, JsonElement> _accounts = null!;
    private Lazy<Task<ControlReport>> _report = null!;

    [OneTimeSetUp]
    public async Task FindFineract()
    {
        var origin = LiveChecks.AddressOrSkip(LiveChecks.MigrationBank);
        _network = new SocketsHttpHandler();
        _client = new FineractClient(
            _network, TimeProvider.System, new Uri(origin, "/fineract-provider/api/v1"), "default", "mifos", LiveChecks.StoreApiPassword());
        _accounts = await ReadAccounts();
        _report = new(() => Reporting.Make(_client));
    }

    [OneTimeTearDown]
    public void Close() => _network?.Dispose();

    private async Task<JsonElement> Get(string path) => ((Answer)await _client.Send(HttpMethod.Get, path)).Body;

    /// <summary>Every account as the list gives it, by its account number.</summary>
    private async Task<Dictionary<string, JsonElement>> ReadAccounts()
    {
        var accounts = new Dictionary<string, JsonElement>();
        for (var offset = 0; ; offset += 200)
        {
            var page = await Get($"/savingsaccounts?offset={offset}&limit=200&orderBy=id&sortOrder=ASC");
            var items = page.GetProperty("pageItems").EnumerateArray().ToList();
            items.ForEach(account => accounts.Add(Json.Text(account, "externalId")!, account));
            if (items.Count == 0 || accounts.Count >= page.GetProperty("totalFilteredRecords").GetInt32())
            {
                return accounts;
            }
        }
    }

    private static List<DirtyRecord> RecordsOf(DirtyKind kind)
    {
        var records = DirtyDataList.Of(Input, Last).Records.Where(record => record.Kind == kind).ToList();
        Assert.That(records, Is.Not.Empty, DirtyRecord.Word(kind));
        return records;
    }

    private static decimal? Summary(JsonElement account, string field) => Json.Decimal(Json.Property(account, "summary"), field);

    /// <summary>Each record of a kind that the bank does not hold as asked, with what it holds.</summary>
    private void Holds(DirtyKind kind, Func<DirtyRecord, JsonElement, bool> asked) =>
        Assert.That(
            RecordsOf(kind).Where(record => !asked(record, _accounts[record.Number])).Select(record => $"{record.Line}: {_accounts[record.Number].GetRawText()}"),
            Is.Empty);

    private async Task<JsonElement> Transaction(DirtyRecord record) =>
        await Get($"/savingsaccounts/external-id/{record.Number}/transactions/external-id/{record.Beside}");

    private async Task<string?> TaxNumberOf(string customer)
    {
        var id = (await Get($"/clients/external-id/{customer}")).GetProperty("id").GetInt64();
        var held = (await Get($"/clients/{id}/identifiers")).EnumerateArray().Where(entry => Json.Text(Json.Property(entry, "documentType"), "name") == "IRD number").ToList();
        Assert.That(held, Has.Count.LessThanOrEqualTo(1), customer);
        return held.Count == 0 ? null : held[0].GetProperty("documentKey").GetString();
    }

    [Test]
    public async Task The_looks_of_book_find_every_step_that_MG6_adds_as_planned()
    {
        StepKind[] kinds =
        [
            StepKind.TaxNumber, StepKind.ChangeRate, StepKind.ApplyAccount, StepKind.Undo, StepKind.Block, StepKind.ClosePaid, StepKind.PostInterest,
        ];
        var steps = Generator.Plans(Input).TakeWhile(plan => plan.Date <= Last)
            .SelectMany(plan => plan.Steps.Where(step => kinds.Contains(step.Kind) || step.Dated is not null).Select(step => (plan.Date, step)))
            .ToList();

        var looks = await Booking.LookAt(_client, steps);

        Assert.That(looks.Select(item => item.Step.Kind).Distinct(), Is.SupersetOf(kinds));
        Assert.That(looks.Where(item => item.Look.State != StepState.AsPlanned).Select(item => $"{item.Step.Line}: {item.Look}"), Is.Empty);
    }

    [Test]
    public async Task The_product_has_the_new_rate_and_each_account_that_was_opened_before_the_change_the_old_one()
    {
        var product = (await Get("/savingsproducts")).EnumerateArray().Single(product => Json.Text(product, "shortName") == "SNZD");

        Assert.That(Json.Decimal(product, "nominalAnnualInterestRate"), Is.EqualTo(4.38m));
        Holds(DirtyKind.RateChanged, (_, account) => Json.Decimal(account, "nominalAnnualInterestRate") == 3.65m);
    }

    [Test]
    public async Task Each_long_unused_account_was_last_active_on_its_day_and_was_posted_the_interest_of_November()
    {
        Holds(DirtyKind.LongUnused, (record, account) => Json.Date(account, "lastActiveTransactionDate") is { } day && BusinessDates.Text(day) == record.Beside);
        foreach (var record in RecordsOf(DirtyKind.LongUnused))
        {
            var search = await Get(
                $"/savingsaccounts/external-id/{record.Number}/transactions/search?fromDate={BusinessDates.Text(December)}&toDate={BusinessDates.Text(December)}&dateFormat=yyyy-MM-dd&locale=en&limit=200");
            Assert.That(
                search.GetProperty("content").EnumerateArray().Select(entry => entry.GetProperty("transactionType").GetProperty("code").GetString()),
                Has.Member("savingsAccountTransactionType.interestPosting"),
                record.Line);
        }
    }

    [Test]
    public void An_account_that_was_closed_is_empty_with_interest_that_was_never_posted_or_holds_the_interest_that_was()
    {
        bool Closed(DirtyRecord record, JsonElement account) =>
            Json.Long(Json.Property(account, "status"), "id") == 600
            && Json.Date(Json.Property(account, "timeline"), "closedOnDate") is { } on && BusinessDates.Text(on) == record.Beside;

        Holds(DirtyKind.ClosedWithInterest, (record, account) => Closed(record, account) && (Summary(account, "accountBalance") ?? 0m) == 0m && Summary(account, "interestNotPosted") > 0m);
        Holds(DirtyKind.ClosedWithBalance, (record, account) => Closed(record, account) && Summary(account, "accountBalance") > 0m);
    }

    [Test]
    public void Each_blocked_account_shows_its_word_and_each_that_was_never_activated_is_submitted()
    {
        Holds(DirtyKind.Blocked, (record, account) => Json.Bool(Json.Property(account, "subStatus"), AccountBlock.Three.Single(block => block.Word == record.Beside).Command) == true);
        Holds(DirtyKind.NeverActivated, (_, account) => Json.Long(Json.Property(account, "status"), "id") == 100);
    }

    [Test]
    public async Task Each_undone_transaction_is_reversed_and_each_back_dated_one_was_submitted_after_its_date()
    {
        foreach (var record in RecordsOf(DirtyKind.Undone))
        {
            Assert.That(Json.Bool(await Transaction(record), "reversed"), Is.True, record.Line);
        }

        foreach (var record in RecordsOf(DirtyKind.BackDated))
        {
            var transaction = await Transaction(record);
            Assert.That(Json.Date(transaction, "submittedOnDate"), Is.GreaterThan(Json.Date(transaction, "date")!.Value), record.Line);
        }
    }

    [Test]
    public async Task Each_second_number_has_the_names_of_its_first()
    {
        foreach (var record in RecordsOf(DirtyKind.SamePerson))
        {
            var (second, first) = (await Get($"/clients/external-id/{record.Number}"), await Get($"/clients/external-id/{record.Beside}"));
            foreach (var name in new[] { "firstname", "lastname" })
            {
                Assert.That(Json.Text(second, name), Is.EqualTo(Json.Text(first, name)).IgnoreCase, record.Line);
            }
        }
    }

    [Test]
    public async Task Each_customer_of_the_four_kinds_of_tax_number_holds_what_its_kind_says()
    {
        foreach (var record in RecordsOf(DirtyKind.NoTaxNumber))
        {
            Assert.That(await TaxNumberOf(record.Number), Is.Null, record.Line);
        }

        foreach (var record in RecordsOf(DirtyKind.TaxNumberFails))
        {
            var text = await TaxNumberOf(record.Number);
            Assert.That(text, Does.Match("^[0-9]{8,9}$"), record.Line);
            Assert.That(IrdNumbers.Passes(text!), Is.False, record.Line);
        }

        foreach (var record in RecordsOf(DirtyKind.TaxNumberSpelled))
        {
            var text = await TaxNumberOf(record.Number);
            Assert.That(text, Does.Match("^[0-9]{2,3}-[0-9]{3}-[0-9]{3}$"), record.Line);
            Assert.That(IrdNumbers.Passes(text!.Replace("-", "", StringComparison.Ordinal)), Is.True, record.Line);
        }

        foreach (var record in RecordsOf(DirtyKind.TaxNumberText))
        {
            Assert.That(await TaxNumberOf(record.Number), Is.EqualTo($"applied for {record.Number}"));
        }
    }

    [Test]
    public void Each_balance_that_corrupt_wrote_is_served_as_written()
    {
        static decimal Read(DirtyRecord record) => decimal.Parse(record.Beside!, System.Globalization.CultureInfo.InvariantCulture);

        Holds(DirtyKind.BelowZero, (record, account) => Summary(account, "accountBalance") == Read(record));
        Holds(DirtyKind.Fraction, (record, account) => Summary(account, "accountBalance") is { } balance && balance - Math.Round(balance, 2, MidpointRounding.ToZero) == Read(record));
    }

    [Test]
    public async Task The_report_differs_in_deposits_and_movements_by_what_corrupt_wrote_and_agrees_in_the_rest()
    {
        var report = await _report.Value;

        var written = RecordsOf(DirtyKind.BelowZero).Concat(RecordsOf(DirtyKind.Fraction)).Select(record => record.Number).ToList();
        foreach (var currency in new[] { "NZD", "USD" })
        {
            var gone = 0m;
            var inCurrency = written.Where(number => Json.Text(Json.Property(_accounts[number], "currency"), "code") == currency).ToList();
            foreach (var number in inCurrency)
            {
                gone += await SumOfTransactions(number) - Summary(_accounts[number], "accountBalance")!.Value;
            }

            Check Named(string name) => report.Checks.Single(check => check.Currency == currency && check.Name == name);
            Assert.That(Named(Check.TrialBalance).Agrees, Is.True, Named(Check.TrialBalance).Line);
            Assert.That(Named(Check.RunningBalances).Agrees, Is.True, Named(Check.RunningBalances).Line);
            var (deposits, movements) = (Named(Check.Deposits).Pairs.Single(), Named(Check.Movements).Pairs.Single());
            Assert.That((deposits.Agrees, movements.Agrees), Is.EqualTo((inCurrency.Count == 0, inCurrency.Count == 0)), currency);
            Assert.That(deposits.SecondAmount!.Value.Minus(deposits.FirstAmount).Value, Is.EqualTo(gone), Named(Check.Deposits).Line);
            Assert.That(movements.FirstAmount.Minus(movements.SecondAmount!.Value).Value, Is.EqualTo(gone), Named(Check.Movements).Line);
        }

        var customers = Generator.Plans(Input).TakeWhile(plan => plan.Date <= Last).SelectMany(plan => plan.Steps).Count(step => step.Kind == StepKind.OpenCustomer);
        Assert.That(report.Lines, Has.Member($"tax-numbers {customers - RecordsOf(DirtyKind.NoTaxNumber).Count}"));
    }

    /// <summary>The credits less the debits of an account's transactions that move money.</summary>
    private async Task<decimal> SumOfTransactions(string number)
    {
        var search = await Get($"/savingsaccounts/external-id/{number}/transactions/search?limit=200");
        Assert.That(search.GetProperty("total").GetInt32(), Is.LessThanOrEqualTo(200));
        return search.GetProperty("content").EnumerateArray()
            .Where(entry => !entry.GetProperty("reversed").GetBoolean()
                && entry.GetProperty("transactionType").GetProperty("code").GetString() is not ("savingsAccountTransactionType.onHold" or "savingsAccountTransactionType.release"))
            .Sum(entry => entry.GetProperty("entryType").GetString() == "CREDIT" ? entry.GetProperty("amount").GetDecimal() : -entry.GetProperty("amount").GetDecimal());
    }

    [Test]
    public async Task The_SHA_256_of_the_reports_text_is_the_figure_the_check_holds()
    {
        var report = await _report.Value;

        Assert.That(report.AsAt, Is.EqualTo(Last));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(report.Text))), Is.EqualTo(Baseline));
    }
}
