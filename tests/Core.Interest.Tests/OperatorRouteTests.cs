using System.Net;
using System.Text.Json;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tests.Support;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R33: the operator routes of interest, in the operator frame. Ana is the operator.</summary>
public sealed class OperatorRouteTests : InterestFixture
{
    private const string Payments = "/operator/core/interest-payments";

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
        var account = await AccountThatHolds(1940.71m);
        await CloseUpTo(Day(10));
        await StartTheProgram();

        var paid = await Program.Post(Payments, Asking(account));

        var row = (await PaymentsOf(account)).Single();
        var payment =
            $$"""{"interestPaymentId":"{{row.InterestPaymentId}}","businessDate":"2026-11-10","accruedInterest":{"amount":"1.74663900","currency":"NZD"},"amount":{"amount":"1.75","currency":"NZD"},"postingId":"{{row.PostingId}}","occasion":"offCycle","paidBy":"ana","paidDateTime":"2026-11-01T02:00:00Z"}""";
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
            await Program.Post(Payments, Asking(AccountNumber.Of("99-0001-0989981-000"))), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"refused","reason":"unknownAccount"}""")));

        await StartTheClose(First);
        var (status, body) = await Program.Post(Payments, Asking(account));
        Assert.That((status, Kind(body)), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "unavailable")));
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

    private static void AnswersInvalid((HttpStatusCode Status, string Body) answer, string field)
    {
        Assert.That((answer.Status, Kind(answer.Body)), Is.EqualTo((HttpStatusCode.BadRequest, "invalidRequest")), answer.Body);
        using var error = JsonDocument.Parse(answer.Body);
        Assert.That(error.RootElement.GetProperty("detail").GetString(), Does.Contain($"'{field}'"));
    }

    private static string? Kind(string body)
    {
        using var error = JsonDocument.Parse(body);
        return error.RootElement.GetProperty("kind").GetString();
    }

    private static string Asking(AccountNumber account) => $$"""{ "accountNumber": "{{account}}" }""";

    private async Task StartTheProgram() => _program = await OperatorRouteProgram.Start(Database.Core, Clock);
}
