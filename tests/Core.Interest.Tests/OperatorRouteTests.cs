using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R33, PE6 R27, PE4 R25, PE7 R10 and MG3 R29: the operator routes of interest, in the operator frame. Ana is the operator.</summary>
public sealed class OperatorRouteTests : InterestFixture
{
    private const string Accounts = "/operator/core/accounts";
    private const string Payments = "/operator/core/interest-payments";
    private const string WriteOffs = "/operator/core/interest-write-offs";
    private const string Comparison = "/operator/core/interest-comparison";
    private const string StateChanges = "/operator/core/account-state-changes";

    private static readonly AccountNumber Nobodys = AccountNumber.Of("99-0001-0989981-001");

    private OperatorRouteProgram? _program;

    private OperatorRouteProgram Program => _program ?? throw new InvalidOperationException("The test started no program.");

    [TearDown]
    public async Task EndTheProgram()
    {
        if (_program is not null)
        {
            await _program.DisposeAsync();
        }
    }

    [Test]
    public async Task An_interest_payment_off_the_cycle_is_paid_and_then_already_paid()
    {
        await Start();
        var account = await AccountOf(await CustomerWith(Given("49091850", 17.5m)), 1940.71m);
        await CloseUpTo(Day(10));
        await StartTheProgram();

        var paid = await Program.Post(Payments, Asking(account));

        var row = (await PaymentsOf(account)).Single();
        var tax = $$"""{"treatment":"chosenRate","rate":"17.5","amount":{"amount":"0.31","currency":"NZD"},"postingId":"{{(await WithholdingsOf(account)).SingleOrDefault()?.PostingId}}","taxDataNumber":1}""";
        var payment =
            $$$"""{"interestPaymentId":"{{{row.InterestPaymentId}}}","businessDate":"2026-11-10","accruedInterest":{"amount":"1.74663900","currency":"NZD"},"amount":{"amount":"1.75","currency":"NZD"},"postingId":"{{{row.PostingId}}}","occasion":"offCycle","paidBy":"ana","paidDateTime":"2026-11-01T02:00:00Z","tax":{{{tax}}},"netAmount":{"amount":"1.44","currency":"NZD"}}""";
        Assert.That(paid, Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"paid","interestPayment":{{payment}}}""")));
        Assert.That(await Program.Post(Payments, Asking(account)), Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"alreadyPaid","interestPayment":{{payment}}}""")));
    }

    [Test]
    public async Task An_interest_payment_that_is_not_made_says_why()
    {
        await Start();
        var (account, closed) = (await AccountThatHolds(0m), await AccountThatHolds(0m));
        await ChangeState(closed, AccountState.Closed);
        await StartTheProgram();

        Assert.That(await Program.Post(Payments, Asking(account)), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"nothingToPay"}""")));
        Assert.That(await Program.Post(Payments, Asking(closed)), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"refused","reason":"accountClosed"}""")));
        Assert.That(
            await Program.Post(Payments, Asking(Nobodys)), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"refused","reason":"unknownAccount"}""")));

        await StartTheClose(First);
        var (status, body) = await Program.Post(Payments, Asking(account));
        Assert.That((status, Kind(body)), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "unavailable")));
    }

    [Test]
    public async Task An_interest_payment_on_the_day_of_a_back_dated_posting_is_refused_with_that_business_date()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(2));
        await Credit(account, 100m, valueDate: Day(1));
        await StartTheProgram();

        Assert.That(
            await Program.Post(Payments, Asking(account)),
            Is.EqualTo((HttpStatusCode.OK, """{"outcome":"refused","reason":"backDatedToday","businessDate":"2026-11-02"}""")));
    }

    [TestCase("""{ "accountNumber": "99-0001-1-000" }""", "accountNumber")]
    [TestCase("""{ "accountNumber": "99-0001-0000045-000", "amount": { "amount": "1.00", "currency": "NZD" } }""", "amount")]
    [TestCase("""{ "accountNumber": "99-0001-0000045-000", "businessDate": "2026-11-01" }""", "businessDate")]
    public async Task A_request_for_an_interest_payment_outside_its_form_answers_400(string body, string field)
    {
        await Start();
        await StartTheProgram();

        AnswersInvalid(await Program.Post(Payments, body), field);
    }

    [Test]
    public async Task Accrued_interest_below_zero_is_written_off_and_is_then_already_written_off()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        await StartTheProgram();

        var writtenOff = await Program.Post(WriteOffs, OfAWriteOff(account));

        var row = (await WriteOffsOf(account)).Single();
        var writeOff =
            $$"""{"interestWriteOffId":"{{row.InterestWriteOffId}}","businessDate":"2026-12-04","accruedInterest":{"amount":"-2.99910000","currency":"NZD"},"amount":{"amount":"3.00","currency":"NZD"},"postingId":"{{row.PostingId}}","reason":"Booked in error","writtenOffBy":"ana","writtenOffDateTime":"2026-11-01T02:00:00Z"}""";
        Assert.That(writtenOff, Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"writtenOff","interestWriteOff":{{writeOff}}}""")));
        Assert.That(await Program.Post(WriteOffs, OfAWriteOff(account)), Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"alreadyWrittenOff","interestWriteOff":{{writeOff}}}""")));
    }

    [Test]
    public async Task A_write_off_of_another_amount_than_the_expected_one_is_refused_with_what_there_is()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        await StartTheProgram();

        Assert.That(
            await Program.Post(WriteOffs, OfAWriteOff(account, "2.99")),
            Is.EqualTo((
                HttpStatusCode.OK,
                """{"outcome":"refused","reason":"notTheExpectedAmount","accruedInterest":{"amount":"-2.99910000","currency":"NZD"},"amount":{"amount":"3.00","currency":"NZD"}}""")));
    }

    [Test]
    public async Task A_write_off_on_the_day_of_a_back_dated_posting_is_refused_with_that_business_date()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        await Credit(account, 100m, valueDate: Day(33));
        await StartTheProgram();

        Assert.That(
            await Program.Post(WriteOffs, OfAWriteOff(account)),
            Is.EqualTo((HttpStatusCode.OK, """{"outcome":"refused","reason":"backDatedToday","businessDate":"2026-12-04"}""")));
    }

    [Test]
    public async Task A_write_off_that_is_not_made_says_why()
    {
        await Start();
        var (account, closed) = (await AccountThatHolds(1000m), await AccountThatHolds(0m));
        await ChangeState(closed, AccountState.Closed);
        await StartTheProgram();

        Assert.That(await Program.Post(WriteOffs, OfAWriteOff(account)), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"nothingToWriteOff"}""")));
        Assert.That(await Program.Post(WriteOffs, OfAWriteOff(closed)), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"refused","reason":"accountClosed"}""")));
        Assert.That(await Program.Post(WriteOffs, OfAWriteOff(Nobodys)), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"refused","reason":"unknownAccount"}""")));

        await StartTheClose(First);
        var (status, body) = await Program.Post(WriteOffs, OfAWriteOff(account));
        Assert.That((status, Kind(body)), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "unavailable")));
    }

    [TestCase("""{ "amount": "0.00", "currency": "NZD" }""", "expectedAmount.amount")]
    [TestCase("""{ "amount": "-3.00", "currency": "NZD" }""", "expectedAmount.amount")]
    [TestCase("""{ "amount": "3.001", "currency": "NZD" }""", "expectedAmount.amount")]
    [TestCase("""{ "amount": 3.00, "currency": "NZD" }""", "expectedAmount.amount")]
    [TestCase("""{ "currency": "NZD" }""", "expectedAmount.amount")]
    [TestCase("""{ "amount": "3.00" }""", "expectedAmount.currency")]
    [TestCase("""{ "amount": "3.00", "currency": "XYZ" }""", "expectedAmount.currency")]
    [TestCase("""{ "amount": "3.00", "currency": "NZD", "sign": "-" }""", "expectedAmount.sign")]
    public async Task An_expected_amount_outside_its_form_answers_400(string value, string named)
    {
        await Start();
        await StartTheProgram();
        var body = JsonNode.Parse(OfAWriteOff(Nobodys))!.AsObject();
        body["expectedAmount"] = JsonNode.Parse(value);

        AnswersInvalid(await Program.Post(WriteOffs, body.ToJsonString()), named);
    }

    [TestCase("accountNumber", "\"99-0001-1-000\"")]
    [TestCase("expectedAmount", null)]
    [TestCase("expectedAmount", "\"3.00\"")]
    [TestCase("reason", null)]
    [TestCase("reason", "\"\"")]
    [TestCase("reason", "TooLong")]
    [TestCase("amount", """{ "amount": "3.00", "currency": "NZD" }""")]
    [TestCase("businessDate", "\"2026-12-04\"")]
    [TestCase("requestId", "\"write-off-1\"")]
    public async Task A_request_for_a_write_off_outside_its_form_answers_400(string field, string? value)
    {
        await Start();
        await StartTheProgram();
        var body = JsonNode.Parse(OfAWriteOff(Nobodys))!.AsObject();
        body.Remove(field);
        if (value is not null)
        {
            body[field] = value == "TooLong" ? new string('x', 141) : JsonNode.Parse(value);
        }

        AnswersInvalid(await Program.Post(WriteOffs, body.ToJsonString()), field);
    }

    /// <summary>MG3 R29: the figures are the opening accrued interest of its accounts in each currency, each rounded by itself.</summary>
    [Test]
    public async Task The_comparison_of_interest_agrees_on_a_bank_that_was_taken_on()
    {
        await Start(BusinessDate.Of(2026, 12, 6), Currency.FromCode("USD"));
        await (await SmallBank.Prepare(Database, Clock)).TakeOn(Database, Clock);
        await StartTheProgram();

        var (status, body) = await Program.Get(Comparison);

        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
        foreach (var (payable, amount, currency) in new[] { ("2020-NZD", "16.70", "NZD"), ("2020-USD", "8.13", "USD") })
        {
            var money = $$"""{"amount":"{{amount}}","currency":"{{currency}}"}""";
            Assert.That(
                body,
                Does.Contain($$$"""{"glAccountNumber":"{{{payable}}}","glBalance":{{{money}}},"accruedInterest":{{{money}}},"difference":{"amount":"0.00","currency":"{{{currency}}}"},"agrees":true}"""));
        }

        Assert.That(body, Does.StartWith("""{"interest":"agree",""").And.EndWith(""","differingAccounts":0,"differingAccountNumbers":[]}"""));
    }

    [Test]
    public async Task The_interest_of_an_account_that_was_taken_on_says_what_it_brought()
    {
        await Start();
        var account = await AccountTakenOn(1000m, 13.16m);
        await StartTheProgram();

        await Reads(
            $"{account}/interest",
            $$$"""{"outcome":"found","accountNumber":"{{{account}}}","productCode":"{{{Snzd}}}","accruedInterest":{"amount":"13.16000000","currency":"NZD"},"roundedAccruedInterest":{"amount":"13.16","currency":"NZD"},"accruedThroughDate":"2026-10-31","openingAccruedInterest":{"amount":"13.16000000","currency":"NZD"},"openingAsAtDate":"2026-10-31"}""");
    }

    [Test]
    public async Task The_interest_of_an_account_its_accruals_and_its_interest_payments_are_read()
    {
        await Start();
        var (account, ofCl) = (await AccountOf(await CustomerWithNoTaxData(), 1940.71m), await AccountOfCl());
        await CloseUpTo(Day(10));
        await StartTheProgram();

        await Reads(
            $"{account}/interest",
            $$$"""{"outcome":"found","accountNumber":"{{{account}}}","productCode":"{{{Snzd}}}","accruedInterest":{"amount":"1.74663900","currency":"NZD"},"roundedAccruedInterest":{"amount":"1.75","currency":"NZD"},"accruedThroughDate":"2026-11-09"}""");
        await Reads(
            $"{ofCl}/interest",
            $$$"""{"outcome":"found","accountNumber":"{{{ofCl}}}","accruedInterest":{"amount":"0.00000000","currency":"NZD"},"roundedAccruedInterest":{"amount":"0.00","currency":"NZD"}}""");
        await Reads(
            $"{account}/accruals/2026-11-09",
            $$$"""{"outcome":"found","accountNumber":"{{{account}}}","accruals":[{"businessDate":"2026-11-09","amount":{"amount":"0.19407100","currency":"NZD"},"balance":{"amount":"1940.71","currency":"NZD"},"rateSetNumber":1}],"more":false}""");
        await Reads($"{account}/interest-payments/0", $$"""{"outcome":"found","accountNumber":"{{account}}","interestPayments":[],"more":false}""");

        await PayOffCycle(account);

        var (row, tax) = ((await PaymentsOf(account)).Single(), (await WithholdingsOf(account)).Single());
        await Reads(
            $"{account}/interest-payments/0",
            $$$"""{"outcome":"found","accountNumber":"{{{account}}}","interestPayments":[{"interestPaymentId":"{{{row.InterestPaymentId}}}","businessDate":"2026-11-10","accruedInterest":{"amount":"1.74663900","currency":"NZD"},"amount":{"amount":"1.75","currency":"NZD"},"postingId":"{{{row.PostingId}}}","occasion":"offCycle","paidBy":"ana","paidDateTime":"2026-11-01T02:00:00Z","tax":{"treatment":"noTaxNumber","rate":"45","amount":{"amount":"0.79","currency":"NZD"},"postingId":"{{{tax.PostingId}}}"},"netAmount":{"amount":"0.96","currency":"NZD"}}],"more":false}""");
        await Reads($"{account}/interest-payments/{row.InterestPaymentId}", $$"""{"outcome":"found","accountNumber":"{{account}}","interestPayments":[],"more":false}""");
        foreach (var read in new[] { "interest", "accruals/2026-11-09", "interest-payments/0" })
        {
            await Reads($"{Nobodys}/{read}", """{"outcome":"unknownAccount"}""");
        }
    }

    [Test]
    public async Task The_interest_adjustments_of_an_account_and_their_days_are_read()
    {
        await Start();
        var account = await AccountThatWasCreditedLate();
        await CloseUpTo(Day(36));
        await StartTheProgram();

        await Reads(
            $"{account}/interest-adjustments/2026-12-01",
            $$$"""{"outcome":"found","accountNumber":"{{{account}}}","interestAdjustments":[{"businessDate":"2026-12-05","amount":{"amount":"2.50000000","currency":"NZD"},"firstValueDate":"2026-11-10"}],"more":false}""");
        await Reads($"{account}/interest-adjustments/2026-12-06", $$"""{"outcome":"found","accountNumber":"{{account}}","interestAdjustments":[],"more":false}""");
        await Reads(
            $"{account}/interest-adjustments/2026-12-05/days/2026-12-04",
            $$$"""{"outcome":"found","accountNumber":"{{{account}}}","businessDate":"2026-12-05","days":[{"date":"2026-12-04","balanceBefore":{"amount":"2336.21","currency":"NZD"},"balanceAfter":{"amount":"3336.21","currency":"NZD"},"rateSetNumber":1,"amount":{"amount":"0.10000000","currency":"NZD"}}],"more":false}""");
        await Reads($"{account}/interest-adjustments/2026-12-04/days/2026-11-01", """{"outcome":"noAdjustment"}""");
        await Reads($"{Nobodys}/interest-adjustments/2026-12-01", """{"outcome":"unknownAccount"}""");
        await Reads($"{Nobodys}/interest-adjustments/2026-12-05/days/2026-11-01", """{"outcome":"unknownAccount"}""");
    }

    [Test]
    public async Task The_interest_write_offs_of_an_account_are_read()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        await StartTheProgram();
        await Reads($"{account}/interest-write-offs/0", $$"""{"outcome":"found","accountNumber":"{{account}}","interestWriteOffs":[],"more":false}""");

        await WriteOff(account, "Booked in error");

        var row = (await WriteOffsOf(account)).Single();
        await Reads(
            $"{account}/interest-write-offs/0",
            $$$"""{"outcome":"found","accountNumber":"{{{account}}}","interestWriteOffs":[{"interestWriteOffId":"{{{row.InterestWriteOffId}}}","businessDate":"2026-12-04","accruedInterest":{"amount":"-2.99910000","currency":"NZD"},"amount":{"amount":"3.00","currency":"NZD"},"postingId":"{{{row.PostingId}}}","reason":"Booked in error","writtenOffBy":"ana","writtenOffDateTime":"2026-11-01T02:00:00Z"}],"more":false}""");
        await Reads($"{account}/interest-write-offs/{row.InterestWriteOffId}", $$"""{"outcome":"found","accountNumber":"{{account}}","interestWriteOffs":[],"more":false}""");
        await Reads($"{Nobodys}/interest-write-offs/0", """{"outcome":"unknownAccount"}""");
    }

    [Test]
    public async Task The_comparison_of_interest_is_read()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(2));
        await StartTheProgram();

        await Compares("agree", "0.10", "0.00", "true", 0, string.Empty);

        WroteWrongInterest = true;
        await PostToTheGl(Pair.Payable, Cash, 0.30m);
        await AsTheOwner("UPDATE core.AccruedInterest SET Amount = 0.101");
        await Compares("differ", "-0.20", "-0.30", "false", 1, $"\"{account}\"");

        async Task Compares(string interest, string balance, string difference, string agrees, int differing, string numbers) => Assert.That(
            await Program.Get(Comparison),
            Is.EqualTo((
                HttpStatusCode.OK,
                $$$"""{"interest":"{{{interest}}}","glAccounts":[{"glAccountNumber":"{{{Pair.Payable}}}","glBalance":{"amount":"{{{balance}}}","currency":"NZD"},"accruedInterest":{"amount":"0.10","currency":"NZD"},"difference":{"amount":"{{{difference}}}","currency":"NZD"},"agrees":{{{agrees}}}}],"differingAccounts":{{{differing}}},"differingAccountNumbers":[{{{numbers}}}]}""")));
    }

    [TestCase("99-0001-0500008-000/interest", "accountNumber")]
    [TestCase("99-0001-0500008-000/accruals/2026-11-09", "accountNumber")]
    [TestCase("99-0001-0500008-000/interest-payments/0", "accountNumber")]
    [TestCase("99-0001-0989981-000/accruals/2026-11-9", "fromBusinessDate")]
    [TestCase("99-0001-0989981-000/accruals/2026-11-31", "fromBusinessDate")]
    [TestCase("99-0001-0989981-000/interest-payments/x", "afterInterestPaymentId")]
    [TestCase("99-0001-0989981-000/interest-payments/-1", "afterInterestPaymentId")]
    [TestCase("99-0001-0989981-000/interest-payments/01", "afterInterestPaymentId")]
    [TestCase("99-0001-0989981-000/interest-payments/1000000000000000000", "afterInterestPaymentId")]
    [TestCase("99-0001-0500008-000/interest-adjustments/2026-11-09", "accountNumber")]
    [TestCase("99-0001-0989981-000/interest-adjustments/2026-11-9", "fromBusinessDate")]
    [TestCase("99-0001-0500008-000/interest-adjustments/2026-11-09/days/2026-11-01", "accountNumber")]
    [TestCase("99-0001-0989981-000/interest-adjustments/2026-11-9/days/2026-11-01", "businessDate")]
    [TestCase("99-0001-0989981-000/interest-adjustments/2026-11-09/days/2026-11-1", "fromDate")]
    [TestCase("99-0001-0500008-000/interest-write-offs/0", "accountNumber")]
    [TestCase("99-0001-0989981-000/interest-write-offs/x", "afterInterestWriteOffId")]
    [TestCase("99-0001-0989981-000/interest-write-offs/-1", "afterInterestWriteOffId")]
    [TestCase("99-0001-0989981-000/interest-write-offs/1000000000000000000", "afterInterestWriteOffId")]
    public async Task A_path_outside_its_form_answers_400(string path, string named)
    {
        await Start();
        await StartTheProgram();

        AnswersInvalid(await Program.Get($"{Accounts}/{path}"), named);
    }

    [Test]
    public async Task The_state_of_an_account_is_changed_once_in_the_name_of_the_operator()
    {
        await Start();
        var account = await AccountThatHolds(0m);
        await StartTheProgram();
        var body = OfAChange(account, "dormant");

        await Answers(StateChanges, body, """{"outcome":"changed","fromAccountState":"open","accountState":"dormant"}""");

        await Answers(StateChanges, body, """{"outcome":"alreadyChanged","fromAccountState":"open","accountState":"dormant"}""");
        body["accountState"] = "closed";
        var (status, error) = await Program.Post(StateChanges, body.ToJsonString());
        Assert.That((status, Kind(error)), Is.EqualTo((HttpStatusCode.Conflict, "requestIdReused")));
        Assert.That(await Scalar(Database.Core, "SELECT ChangedBy FROM core.AccountStateChange"), Is.EqualTo("ana"));
        Assert.That(await Scalar(Database.Core, "SELECT Reason FROM core.AccountStateChange"), Is.EqualTo("At the customer's request"));

        await Refuses(OfAChange(account, "dormant"), "\"sameState\",\"accountState\":\"dormant\"");
        await Answers(StateChanges, OfAChange(account, "closed"), """{"outcome":"changed","fromAccountState":"dormant","accountState":"closed"}""");
        await Refuses(OfAChange(account, "open"), $"\"accountClosed\",\"accountNumber\":\"{account}\"");
        await Refuses(OfAChange(Nobodys, "closed"), $"\"unknownAccount\",\"accountNumber\":\"{Nobodys}\"");
    }

    [Test]
    public async Task A_closing_that_cannot_be_is_refused_with_what_stands_in_its_way()
    {
        await Start();
        var (account, held) = (await AccountThatHolds(1940.71m), await AccountThatHolds(5m));
        await CloseUpTo(Day(10));
        await StartTheProgram();

        await Refuses(
            OfAChange(account, "closed"),
            "\"accruedInterest\",\"accruedInterest\":{\"amount\":\"1.74663900\",\"currency\":\"NZD\"},\"roundedAccruedInterest\":{\"amount\":\"1.75\",\"currency\":\"NZD\"}");
        await Refuses(OfAChange(held, "closed"), "\"balanceNotZero\",\"balance\":{\"amount\":\"5.00\",\"currency\":\"NZD\"}");
        await Hold(held, 4m);
        await Refuses(OfAChange(held, "closed"), "\"holdsInPlace\",\"amountOnHold\":{\"amount\":\"4.00\",\"currency\":\"NZD\"}");
        await Freeze(held);
        var freeze = await Scalar(Database.Core, "SELECT MAX(AccountFreezeId) FROM core.AccountFreeze");
        await Refuses(OfAChange(held, "closed"), $"\"accountFrozen\",\"accountNumber\":\"{held}\",\"accountFreezeId\":\"{freeze}\",\"blocks\":\"allActivity\"");

        await StartTheClose(Day(10));
        var (status, body) = await Program.Post(StateChanges, OfAChange(account, "closed").ToJsonString());
        Assert.That((status, Kind(body)), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "unavailable")));
    }

    [Test]
    public async Task A_closing_on_the_day_of_a_back_dated_posting_is_refused_with_that_business_date()
    {
        await Start();
        var account = await AccountThatHolds(0m);
        await CloseUpTo(Day(3));
        await Credit(account, 100m, valueDate: Day(1));
        await Debit(account, 100m);
        await StartTheProgram();

        await Refuses(OfAChange(account, "closed"), "\"backDatedToday\",\"businessDate\":\"2026-11-03\"");
    }

    /// <summary>PE5 R5: the test writes the date past the code, and puts it right again.</summary>
    [Test]
    public async Task A_change_to_open_of_an_account_that_is_unused_since_a_later_date_is_refused_with_that_date()
    {
        await Start();
        var account = await AccountThatHolds(0m);
        await StartTheProgram();
        await Answers(StateChanges, OfAChange(account, "dormant"), """{"outcome":"changed","fromAccountState":"open","accountState":"dormant"}""");
        await AsTheOwner("UPDATE core.AccountBalance SET UnusedSince = '2026-11-05'");

        await Refuses(OfAChange(account, "open"), $"\"unusedSinceLaterDate\",\"accountNumber\":\"{account}\",\"unusedSinceDate\":\"2026-11-05\"");

        await AsTheOwner("UPDATE core.AccountBalance SET UnusedSince = '2026-11-01'");
    }

    [TestCase("requestId", null)]
    [TestCase("requestId", "\"111111111111111111111111111111111111\"")]
    [TestCase("accountNumber", "\"99-0001-0500008-000\"")]
    [TestCase("accountState", "\"frozen\"")]
    [TestCase("accountState", "\"Closed\"")]
    [TestCase("reason", null)]
    [TestCase("reason", "\"\"")]
    [TestCase("reason", "\"two\\nlines\"")]
    [TestCase("narrative", "\"Rent\"")]
    public async Task A_change_of_state_outside_its_form_answers_400(string field, string? value)
    {
        await Start();
        await StartTheProgram();
        var body = OfAChange(Nobodys, "dormant");
        body.Remove(field);
        if (value is not null)
        {
            body[field] = JsonNode.Parse(value);
        }

        AnswersInvalid(await Program.Post(StateChanges, body.ToJsonString()), field);
    }

    /// <summary>PE5 R12: EOD makes an account dormant under a request id that names its date and the account, so no operator may take one first.</summary>
    [Test]
    public async Task A_change_of_state_under_a_request_id_of_EODs_answers_400_and_writes_nothing()
    {
        await Start();
        var account = await AccountThatHolds(0m);
        await StartTheProgram();
        var body = OfAChange(account, "dormant");

        foreach (var request in new[] { "EOD-DOR-2026-11-04-1", "EOD-1" })
        {
            body["requestId"] = request;
            AnswersInvalid(await Program.Post(StateChanges, body.ToJsonString()), "requestId");
        }

        Assert.That(await Scalar(Database.Core, "SELECT COUNT(*) FROM core.AccountStateChange"), Is.EqualTo(0));
        body["requestId"] = "eod-1";
        await Answers(StateChanges, body, """{"outcome":"changed","fromAccountState":"open","accountState":"dormant"}""");
    }

    [Test]
    public async Task With_no_good_credential_each_answers_401()
    {
        await Start();
        await StartTheProgram();
        Program.Client.DefaultRequestHeaders.Authorization = new("Bearer", "another0123456789abcdefghijklmnopqrs");

        foreach (var route in OperatorRoutes.Table)
        {
            var path = route.Path.Replace("{accountNumber}", Nobodys.Value, StringComparison.Ordinal)
                .Replace("{fromBusinessDate}", "2026-11-01", StringComparison.Ordinal).Replace("{afterInterestPaymentId}", "0", StringComparison.Ordinal)
                .Replace("{businessDate}", "2026-11-02", StringComparison.Ordinal).Replace("{fromDate}", "2026-11-01", StringComparison.Ordinal)
                .Replace("{afterInterestWriteOffId}", "0", StringComparison.Ordinal).Replace("{customerNumber}", "C100001", StringComparison.Ordinal)
                .Replace("{currency}", "NZD", StringComparison.Ordinal).Replace("{firstMonth}", "2026-12", StringComparison.Ordinal).Replace("{lastMonth}", "2026-12", StringComparison.Ordinal)
                .Replace("{afterAccountNumber}", "0", StringComparison.Ordinal).Replace("{afterCustomerNumber}", "C000000", StringComparison.Ordinal);
            Assert.That(path, Does.Not.Contain("{"));
            var (status, _) = route.Method == "GET" ? await Program.Get(path) : await Program.Post(path, "{}");
            Assert.That(status, Is.EqualTo(HttpStatusCode.Unauthorized), path);
        }
    }

    [Test]
    public void The_table_of_Core_Interest() =>
        Assert.That(OperatorRoutes.Table.Select(route => $"{route.Method} {route.Path}"), Is.EquivalentTo(new[]
        {
            $"GET {Accounts}/{{accountNumber}}/interest",
            $"GET {Accounts}/{{accountNumber}}/accruals/{{fromBusinessDate}}",
            $"GET {Accounts}/{{accountNumber}}/interest-payments/{{afterInterestPaymentId}}",
            $"GET {Accounts}/{{accountNumber}}/interest-adjustments/{{fromBusinessDate}}",
            $"GET {Accounts}/{{accountNumber}}/interest-adjustments/{{businessDate}}/days/{{fromDate}}",
            $"GET {Accounts}/{{accountNumber}}/interest-write-offs/{{afterInterestWriteOffId}}",
            $"POST {Payments}",
            $"POST {WriteOffs}",
            $"GET {Comparison}",
            $"POST {StateChanges}",
            "POST /operator/core/customers/{customerNumber}/tax-data",
            "GET /operator/core/customers/{customerNumber}/tax-data",
            "GET /operator/core/tax-reports/{currency}/{firstMonth}/{lastMonth}",
            "GET /operator/core/tax-reports/{currency}/{firstMonth}/{lastMonth}/lines/{afterAccountNumber}",
            "GET /operator/core/customers/{customerNumber}/single-customer-view",
            "GET /operator/core/single-customer-views/{afterCustomerNumber}",
        }));

    private async Task Reads(string path, string answer) => Assert.That(await Program.Get($"{Accounts}/{path}"), Is.EqualTo((HttpStatusCode.OK, answer)), path);

    private async Task Answers(string path, JsonObject body, string answer) => Assert.That(await Program.Post(path, body.ToJsonString()), Is.EqualTo((HttpStatusCode.OK, answer)));

    private Task Refuses(JsonObject body, string reason) => Answers(StateChanges, body, $$$"""{"outcome":"refused","reason":{{{reason}}}}""");

    private static JsonObject OfAChange(AccountNumber account, string state) => new()
    {
        ["requestId"] = AccountsFixtures.RequestId().Value, ["accountNumber"] = account.Value, ["accountState"] = state, ["reason"] = "At the customer's request",
    };

    private static void AnswersInvalid((HttpStatusCode Status, string Body) answer, string field)
    {
        Assert.That((answer.Status, Kind(answer.Body)), Is.EqualTo((HttpStatusCode.BadRequest, "invalidRequest")), answer.Body);
        using var error = JsonDocument.Parse(answer.Body);
        Assert.That(error.RootElement.GetProperty("detail").GetString(), Does.Contain($"'{field}'"));
    }

    private static string? Kind(string body)
    {
        using var error = JsonDocument.Parse(body);
        return error.RootElement.TryGetProperty("kind", out var kind) ? kind.GetString() : null;
    }

    private static string OfAWriteOff(AccountNumber account, string expected = "3.00") =>
        $$$"""{ "accountNumber": "{{{account}}}", "expectedAmount": { "amount": "{{{expected}}}", "currency": "NZD" }, "reason": "Booked in error" }""";

    private static string Asking(AccountNumber account) => $$"""{ "accountNumber": "{{account}}" }""";

    private async Task StartTheProgram() => _program = await OperatorRouteProgram.Start(Database.Core, Clock);
}
