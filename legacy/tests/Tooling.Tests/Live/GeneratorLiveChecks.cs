using System.Text.Json;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG3 R33: the live checks of LG3. They run against a Fineract in which <c>book</c> has booked every business date
/// up to the one Fineract has, only when <c>MYBANK_LEGACY_TEST_FINERACT</c> holds the address it listens at. Each
/// uses the real client. None writes.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class GeneratorLiveChecks
{
    private SocketsHttpHandler _network = null!;
    private FineractClient _client = null!;

    [SetUp]
    public void FindFineract()
    {
        var origin = LiveChecks.AddressOrSkip(LiveChecks.DefaultBank);
        _network = new SocketsHttpHandler();
        _client = new FineractClient(
            _network, TimeProvider.System, new Uri(origin, "/fineract-provider/api/v1"), "default", "mifos", LiveChecks.StoreApiPassword());
    }

    [TearDown]
    public void Close() => _network?.Dispose();

    [Test]
    public async Task The_reads_of_book_give_a_business_date_not_before_the_first_the_four_products_and_the_payment_type()
    {
        var date = await Booking.ReadBusinessDate(_client);
        var products = await Booking.ReadProducts(_client);
        var paymentType = await Booking.ReadPaymentType(_client);

        Assert.That(date, Is.GreaterThanOrEqualTo(BankInput.Default.FirstBusinessDate));
        Assert.That(products.Keys, Is.SupersetOf(new[] { "SNZD", "SUSD", "CNZD", "CUSD" }));
        Assert.That(paymentType, Is.Not.Null);
    }

    [Test]
    public async Task The_looks_of_book_find_every_step_of_the_plan_of_Fineracts_business_date_as_planned()
    {
        var looks = await Booking.LookAt(_client, BankInput.Default);

        Assert.That(looks, Is.Not.Empty);
        Assert.That(
            looks.Where(item => item.Look.State != StepState.AsPlanned).Select(item => $"{item.Step.Line}: {item.Look}"),
            Is.Empty);
    }

    [TestCase("99-0001-0000002-000", "CNZD", "NZD")]
    [TestCase("99-0001-0000002-001", "CUSD", "USD")]
    [TestCase("99-0001-0000010-000", "CNZD", "NZD")]
    [TestCase("99-0001-0000010-001", "CUSD", "USD")]
    [TestCase("99-0001-0000029-000", "CNZD", "NZD")]
    [TestCase("99-0001-0000029-001", "CUSD", "USD")]
    public async Task Each_corporate_account_is_active_has_its_product_and_currency_and_holds_its_planned_balance(string number, string product, string currency)
    {
        var date = await Booking.ReadBusinessDate(_client);
        var products = await Booking.ReadProducts(_client);

        var account = ((Answer)await _client.Send(HttpMethod.Get, $"/savingsaccounts/external-id/{number}")).Body;

        Assert.That(account.GetProperty("status").GetProperty("id").GetInt32(), Is.EqualTo(300));
        Assert.That(account.GetProperty("savingsProductId").GetInt64(), Is.EqualTo(products[product]));
        Assert.That(account.GetProperty("currency").GetProperty("code").GetString(), Is.EqualTo(currency));
        Assert.That(account.GetProperty("summary").GetProperty("accountBalance").GetDecimal(), Is.EqualTo(PlannedBalance(number, date)));
    }

    [Test]
    public async Task A_customer_number_no_customer_has_and_an_account_number_that_fails_its_check_are_refusals_404()
    {
        Assert.That(AccountNumber.Read("99-0001-0000003-000").Problem, Is.EqualTo(AccountNumberProblem.Check));

        var customer = (Refusal)await _client.Send(HttpMethod.Get, "/clients/external-id/C999999");
        var search = (Refusal)await _client.Send(
            HttpMethod.Get, "/savingsaccounts/external-id/99-0001-0000003-000/transactions/search?fromDate=2026-11-01&toDate=2026-11-01&dateFormat=yyyy-MM-dd&locale=en&limit=200");

        Assert.That((customer.Status, customer.Code), Is.EqualTo((404, "error.msg.resource.not.found")));
        Assert.That((search.Status, search.Code), Is.EqualTo((404, "error.msg.resource.not.found")));
    }

    /// <summary>R11: the plan's deposits to an account less its withdrawals, up to the business date.</summary>
    private static decimal PlannedBalance(string number, DateOnly date) =>
        Generator.Plans(BankInput.Default).TakeWhile(plan => plan.Date <= date)
            .SelectMany(plan => plan.Steps)
            .Where(step => step.Account?.Number.ToString() == number)
            .Sum(step => step.Kind switch
            {
                StepKind.Deposit => FakeBank.Decimal(step.Amount!),
                StepKind.Withdrawal => -FakeBank.Decimal(step.Amount!),
                _ => 0m,
            });
}
