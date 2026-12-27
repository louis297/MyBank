using Microsoft.EntityFrameworkCore;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Interest.Tests.Support;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Interest.Tests;

/// <summary>
/// PE4 R1 to R3: what the database keeps of tax data and of withholdings, whatever the code does. Each test is connected as the module login and writes these
/// rows itself, on a fresh database with two customers of its own and an account that has two interest payments.
/// </summary>
public sealed class TaxRightsTests : InterestFixture
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const int IndexBroken = 2601;
    private const string At = "'2026-11-01T02:00:00+00:00'";
    private const string One = "C900001";
    private const string Another = "C900002";

    private long _account;
    private long _posting;
    private long _first;
    private long _second;

    [SetUp]
    public async Task TwoCustomersAndTwoInterestPayments()
    {
        await Start();
        WroteWrongInterest = true;
        _account = (await IdOf(await AccountThatHolds(1000m))).Value;
        await AccountThatHolds(5m);
        _posting = (long)(await Scalar(Database.Core, "SELECT MIN(PostingId) FROM core.Posting"))!;
        var other = (long)(await Scalar(Database.Core, "SELECT MAX(PostingId) FROM core.Posting"))!;
        foreach (var customer in new[] { One, Another })
        {
            await Succeeds(
                "INSERT INTO core.Customer (CustomerNumber, CustomerKind, Name, OpenedOn, OpenedBy, OpenedAt, RequestId) " +
                $"VALUES (N'{customer}', N'person', N'Aroha', '2026-11-01', N'local', {At}, N'opens-{customer}')");
        }

        _first = await Paid("2026-11-01", _posting);
        _second = await Paid("2026-11-02", other);
    }

    [Test]
    public async Task The_model_writes_tax_data_and_a_withholding_and_reads_them_back()
    {
        var at = Clock.GetUtcNow();
        await using (var context = InterestStore.Contexts(Database.Core).Create())
        {
            context.Add(new CustomerTaxDataRecord
            {
                CustomerNumber = One, TaxDataNumber = 1, HoldsFrom = Day(3), TaxNumber = "49091850", ChosenRate = 17.5m, Exempt = false, SetOn = Day(1), SetBy = "ana", SetAt = at,
                RequestId = "TD-1",
            });
            context.Add(new CustomerTaxDataRecord
            {
                CustomerNumber = One, TaxDataNumber = 2, HoldsFrom = Day(1), TaxNumber = null, ChosenRate = null, Exempt = true, SetOn = Day(1), SetBy = "ana", SetAt = at, RequestId = "TD-2",
            });
            await context.SaveChangesAsync();
            context.Add(new WithholdingRecord
            {
                InterestPaymentId = _first, AccountId = _account, Currency = Nzd, CustomerNumber = One, TaxDataNumber = 1, Treatment = Treatment.ChosenRate, Rate = 17.5m, Amount = NzdOf(0.93m),
                PostingId = _posting,
            });
            context.Add(new WithholdingRecord
            {
                InterestPaymentId = _second, AccountId = _account, Currency = Nzd, CustomerNumber = One, TaxDataNumber = 2, Treatment = Treatment.Exempt, Rate = null, Amount = NzdOf(0m),
                PostingId = null,
            });
            await context.SaveChangesAsync();
        }

        Assert.That(
            await Scalar(
                Database.Core, $"SELECT CONCAT(HoldsFrom, ' ', TaxNumber, ' ', ChosenRate, ' ', Exempt, ' ', SetOn, ' ', SetBy, ' ', RequestId) FROM core.CustomerTaxData WHERE CustomerNumber = N'{One}' AND TaxDataNumber = 1"),
            Is.EqualTo("2026-11-03 49091850 17.50 0 2026-11-01 ana TD-1"));
        Assert.That(
            await Scalar(Database.Core, $"SELECT CONCAT(Currency, ' ', CustomerNumber, ' ', TaxDataNumber, ' ', Treatment, ' ', Rate, ' ', Amount) FROM core.Withholding WHERE InterestPaymentId = {_first}"),
            Is.EqualTo("NZD C900001 1 chosenRate 17.50 0.9300"));

        await using var again = InterestStore.Contexts(Database.Core).Create();
        var chosen = await again.CustomerTaxData.SingleAsync(row => row.CustomerNumber == One && row.TaxDataNumber == 1);
        var exempt = await again.CustomerTaxData.SingleAsync(row => row.CustomerNumber == One && row.HoldsFrom == Day(1));
        var taxed = await again.Withholdings.SingleAsync(row => row.Treatment == Treatment.ChosenRate);
        var untaxed = await again.Withholdings.SingleAsync(row => row.InterestPaymentId == _second);
        Assert.That(
            (chosen.HoldsFrom, chosen.TaxNumber, chosen.ChosenRate, chosen.Exempt, chosen.SetOn, chosen.SetBy, chosen.SetAt, chosen.RequestId),
            Is.EqualTo((Day(3), "49091850", 17.5m, false, Day(1), "ana", at, "TD-1")));
        Assert.That((exempt.TaxDataNumber, exempt.TaxNumber, exempt.ChosenRate, exempt.Exempt), Is.EqualTo((2, (string?)null, (decimal?)null, true)));
        Assert.That(
            (taxed.InterestPaymentId, taxed.AccountId, taxed.CustomerNumber, taxed.TaxDataNumber, taxed.Rate, taxed.Amount, taxed.PostingId),
            Is.EqualTo((_first, _account, One, 1, 17.5m, NzdOf(0.93m), _posting)));
        Assert.That((untaxed.Treatment, untaxed.Rate, untaxed.Amount, untaxed.PostingId), Is.EqualTo((Treatment.Exempt, (decimal?)null, NzdOf(0m), (long?)null)));
    }

    [Test]
    public async Task Tax_data_is_one_for_a_customer_and_a_number_and_one_for_a_request_and_what_it_cannot_be()
    {
        await Succeeds(TaxData());
        await Succeeds(TaxData(number: 2, taxNumber: "NULL", rate: "NULL"));
        await Succeeds(TaxData(number: 3, holdsFrom: "2026-11-09", exempt: 1));
        await Succeeds(TaxData(customer: Another, rate: "0"));
        await Succeeds(TaxData(customer: Another, number: 2, rate: "100"));

        await IsRefused(TaxData(), KeyBroken, "a second record of one customer and number");
        await IsRefused(TaxData(number: 4, request: "TD-C900001-1"), KeyBroken, "a second record of one request id");
        await IsRefused(TaxData(customer: "C999999"), ConstraintBroken, "tax data of a customer that is not there");
        await IsRefused(TaxData(number: 0), ConstraintBroken, "tax data with the number 0");
        await IsRefused(TaxData(number: 4, holdsFrom: "2026-10-31"), ConstraintBroken, "tax data that holds from a date before the one on which it was set");
        await IsRefused(TaxData(number: 4, rate: "100.01"), ConstraintBroken, "a chosen rate above 100");
        await IsRefused(TaxData(number: 4, rate: "-0.01"), ConstraintBroken, "a chosen rate below zero");
        await IsRefused(TaxData(number: 4, taxNumber: "N''"), ConstraintBroken, "an empty tax number");
        await IsRefused(TaxData(number: 4, by: string.Empty), ConstraintBroken, "tax data that nobody set");
        await IsRefused(TaxData(number: 4, request: string.Empty), ConstraintBroken, "an empty request id");
    }

    [Test]
    public async Task A_withholding_is_one_for_an_interest_payment_and_one_for_a_posting_and_what_it_cannot_be()
    {
        await Succeeds(TaxData());
        await Succeeds(Withholding(_first));

        await IsRefused(Withholding(_first, posting: "NULL", amount: "0"), KeyBroken, "a second withholding of one interest payment");
        await IsRefused(Withholding(_second), IndexBroken, "a second withholding of one posting");
        await IsRefused(Withholding(_second + 100, amount: "0", posting: "NULL"), ConstraintBroken, "a withholding of an interest payment that is not there");
        foreach (var (statement, what) in new[]
        {
            (Withholding(_second, posting: "999999"), "of a posting that is not there"),
            (Zero(currency: "USD"), "in another currency than its account"),
            (Zero(account: _account + 100), "of an account that is not there"),
            (Zero(customer: "C999999", taxData: "NULL"), "of a customer that is not there"),
            (Zero(taxData: "2"), "by tax data that is not there"),
            (Zero(customer: Another), "by the tax data of another customer"),
            (Zero(treatment: "someRate"), "with a treatment that is no word of the list"),
            (Zero(treatment: "exempt"), "exempt, with a rate"),
            (Withholding(_second, treatment: "exempt", rate: "NULL", posting: "NULL"), "exempt, with an amount"),
            (Zero(rate: "NULL"), "not exempt, with no rate"),
            (Zero(rate: "100.01"), "with a rate above 100"),
            (Zero(taxData: "NULL"), "of a chosen rate, with no tax data"),
            (Zero(treatment: "exempt", rate: "NULL", taxData: "NULL"), "exempt, with no tax data"),
            (Withholding(_second, amount: "-0.01", posting: "NULL"), "with an amount below zero"),
            (Withholding(_second, posting: "NULL"), "with an amount and no posting"),
            (Withholding(_second, amount: "0", posting: "OTHER"), "with a posting and no amount"),
        })
        {
            await IsRefused(statement.Replace("OTHER", $"{_posting + 1}", StringComparison.Ordinal), ConstraintBroken, "a withholding " + what);
        }

        await Succeeds(Zero(treatment: "noTaxNumber", rate: "45", taxData: "NULL"));
    }

    [Test]
    public async Task A_withholding_of_a_customer_who_is_exempt_has_no_rate_and_no_posting()
    {
        await Succeeds(TaxData(exempt: 1));

        await Succeeds(Zero(treatment: "exempt", rate: "NULL"));
        await Succeeds(Withholding(_first, treatment: "defaultRate", rate: "33"));
    }

    [Test]
    public async Task What_is_written_once_is_never_changed_and_never_removed()
    {
        await Succeeds(TaxData());
        await Succeeds(Withholding(_first));

        await IsRefused("UPDATE core.Withholding SET Rate = 33", PermissionDenied, "a change of a withholding");
        await IsRefused("DELETE FROM core.Withholding", PermissionDenied, "a deletion of a withholding");
        await IsRefused("UPDATE core.CustomerTaxData SET ChosenRate = 33", PermissionDenied, "a change of tax data");
        await IsRefused($"DELETE FROM core.CustomerTaxData WHERE CustomerNumber = N'{Another}'", PermissionDenied, "a deletion of tax data");
    }

    [Test]
    public async Task Another_module_reads_neither_tax_data_nor_withholdings()
    {
        Assert.That(await ErrorOf(Database.Channels, "SELECT * FROM core.CustomerTaxData"), Is.EqualTo(PermissionDenied));
        Assert.That(await ErrorOf(Database.Channels, "SELECT * FROM core.Withholding"), Is.EqualTo(PermissionDenied));
    }

    /// <summary>Writes an interest payment of the account, and gives its id.</summary>
    private async Task<long> Paid(string date, long posting)
    {
        await Succeeds(
            "INSERT INTO core.InterestPayment (AccountId, BusinessDate, Currency, AccruedInterest, Amount, PostingId, OffCycle, PaidBy, PaidAt) " +
            $"VALUES ({_account}, '{date}', 'NZD', 5.29, 5.29, {posting}, 1, N'ana', {At})");
        return (long)(await Scalar(Database.Core, $"SELECT InterestPaymentId FROM core.InterestPayment WHERE PostingId = {posting}"))!;
    }

    private async Task Succeeds(string statement) => Assert.That(await ErrorOf(Database.Core, statement), Is.Null, statement);

    private async Task IsRefused(string statement, int error, string what) => Assert.That(await ErrorOf(Database.Core, statement), Is.EqualTo(error), what);

    private static string TaxData(
        string customer = One, int number = 1, string holdsFrom = "2026-11-01", string taxNumber = "N'49091850'", string rate = "17.5", int exempt = 0, string by = "ana", string? request = null) =>
        "INSERT INTO core.CustomerTaxData (CustomerNumber, TaxDataNumber, HoldsFrom, TaxNumber, ChosenRate, Exempt, SetOn, SetBy, SetAt, RequestId) " +
        $"VALUES (N'{customer}', {number}, '{holdsFrom}', {taxNumber}, {rate}, {exempt}, '2026-11-01', N'{by}', {At}, N'{request ?? $"TD-{customer}-{number}"}')";

    /// <summary>A withholding of the second interest payment, of no tax.</summary>
    private string Zero(string treatment = "chosenRate", string rate = "17.5", string taxData = "1", string customer = One, string currency = "NZD", long? account = null) =>
        Withholding(_second, treatment, rate, "0", "NULL", taxData, customer, currency, account);

    private string Withholding(
        long payment, string treatment = "chosenRate", string rate = "17.5", string amount = "0.93", string? posting = null, string taxData = "1", string customer = One, string currency = "NZD",
        long? account = null) =>
        "INSERT INTO core.Withholding (InterestPaymentId, AccountId, Currency, CustomerNumber, TaxDataNumber, Treatment, Rate, Amount, PostingId) " +
        $"VALUES ({payment}, {account ?? _account}, '{currency}', N'{customer}', {taxData}, N'{treatment}', {rate}, {amount}, {posting ?? $"{_posting}"})";
}
