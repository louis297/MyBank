using System.Net;
using System.Text.Json;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL2 R16: the four operator routes of customers and accounts, in the operator frame. Ana is the operator.</summary>
public sealed class OperatorRouteTests : AccountsFixture
{
    private const string Customers = "/operator/core/customers";
    private const string Accounts = "/operator/core/accounts";
    private const string UnknownCustomer = "C000004";

    private OperatorRouteProgram _program = null!;

    [TearDown]
    public async Task EndTheProgram()
    {
        if (_program is not null)
        {
            await _program.DisposeAsync();
        }
    }

    [Test]
    public async Task The_first_customer_and_its_first_accounts_are_opened_and_read()
    {
        await InFastForward();
        await Start();
        var (deposits, inNzd) = (await Deposits(), NewRequest());

        await Answers(_program.Post(Customers, Person(NewRequest())), """{"outcome":"opened","customerNumber":"C100001"}""");
        await Answers(
            _program.Get($"{Customers}/C100001"),
            """{"outcome":"found","customerNumber":"C100001","customerKind":"person","name":"Aroha Ngata","openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z","accounts":[]}""");

        await Answers(_program.Post(Accounts, Account(inNzd, "C100001", "NZD", deposits)), """{"outcome":"opened","accountNumber":"99-0001-0500007-000"}""");
        await Answers(_program.Post(Accounts, Account(NewRequest(), "C100001", "NZD", deposits)), """{"outcome":"opened","accountNumber":"99-0001-0500015-000"}""");
        await Answers(
            _program.Get($"{Customers}/C100001"),
            """{"outcome":"found","customerNumber":"C100001","customerKind":"person","name":"Aroha Ngata","openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z","accounts":[{"accountNumber":"99-0001-0500007-000","currency":"NZD","openedDate":"2027-03-01"},{"accountNumber":"99-0001-0500015-000","currency":"NZD","openedDate":"2027-03-01"}]}""");
        var id = (await AccountRows(inNzd)).Single().AccountId;
        await Answers(
            _program.Get($"{Accounts}/99-0001-0500007-000"),
            $$$"""{"outcome":"found","accountNumber":"99-0001-0500007-000","accountId":"{{{id}}}","customerNumber":"C100001","currency":"NZD","glAccountNumber":"{{{deposits}}}","openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z","balance":{"amount":"0.00","currency":"NZD"},"availableBalance":{"amount":"0.00","currency":"NZD"},"lastLineNumber":0}""");
    }

    [Test]
    public async Task A_customer_is_opened_once_for_a_request_id()
    {
        await OnTheSharedDatabase();
        await Start();
        var request = NewRequest();

        var opened = await _program.Post(Customers, Person(request));
        var row = (await CustomerRows(request)).Single();

        Assert.That(opened, Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"opened","customerNumber":"{{row.CustomerNumber}}"}""")));
        Assert.That((row.OpenedBy, row.Content()), Is.EqualTo(("ana", Aroha)));
        await Answers(_program.Post(Customers, Person(request)), $$"""{"outcome":"alreadyOpened","customerNumber":"{{row.CustomerNumber}}"}""");
        AssertReused(await _program.Post(Customers, Person(request, "Another Name")));
        Assert.That(await CustomerRows(request), Has.Count.EqualTo(1));
    }

    [TestCase("""{ "customerKind": "person", "name": "Aroha Ngata" }""", "requestId")]
    [TestCase("""{ "requestId": "abcdefghijklmnopqrstuvwxyzABCDEFGHIJ", "customerKind": "person", "name": "Aroha Ngata" }""", "requestId")]
    [TestCase("""{ "requestId": "*", "customerKind": "Person", "name": "Aroha Ngata" }""", "customerKind")]
    [TestCase("""{ "requestId": "*", "customerKind": "person" }""", "name")]
    [TestCase("""{ "requestId": "*", "customerKind": "person", "name": "" }""", "name")]
    [TestCase("""{ "requestId": "*", "customerKind": "person", "name": "140+" }""", "name")]
    [TestCase("""{ "requestId": "*", "customerKind": "person", "name": 17 }""", "name")]
    [TestCase("""{ "requestId": "*", "customerKind": "person", "name": "Aroha \ud83d" }""", "name")]
    [TestCase("""{ "requestId": "*", "customerKind": "person", "name": "Aroha Ngata", "customerNumber": "C100001" }""", "customerNumber")]
    public async Task A_customer_outside_its_form_answers_400_and_none_is_opened(string body, string named)
    {
        await InFastForward();
        await Start();

        AssertInvalid(await _program.Post(Customers, body.Replace("*", $"{NewRequest()}", StringComparison.Ordinal).Replace("140+", new string('a', 141), StringComparison.Ordinal)), named);

        Assert.That(await Count(NumberSeries.Customer), Is.Zero);
    }

    [Test]
    public async Task A_customer_that_is_not_there_is_unknown_and_a_number_outside_its_form_answers_400()
    {
        await OnTheSharedDatabase();
        await Start();

        await Answers(_program.Get($"{Customers}/{UnknownCustomer}"), """{"outcome":"unknownCustomer"}""");
        AssertInvalid(await _program.Get($"{Customers}/C10001"), "customerNumber");
        AssertInvalid(await _program.Get($"{Customers}/c100001"), "customerNumber");
    }

    [Test]
    public async Task An_account_is_opened_once_for_a_request_id()
    {
        await OnTheSharedDatabase();
        await Start();
        var (request, customer, deposits) = (NewRequest(), await Customer(), await Deposits());

        var opened = await _program.Post(Accounts, Account(request, customer.Value, "NZD", deposits));
        var row = (await AccountRows(request)).Single();

        Assert.That(opened, Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"opened","accountNumber":"{{row.AccountNumber}}"}""")));
        Assert.That(row.OpenedBy, Is.EqualTo("ana"));
        await Answers(_program.Post(Accounts, Account(request, customer.Value, "NZD", deposits)), $$"""{"outcome":"alreadyOpened","accountNumber":"{{row.AccountNumber}}"}""");
        AssertReused(await _program.Post(Accounts, Account(request, UnknownCustomer, "NZD", deposits)));
        Assert.That(await AccountRows(request), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Each_refusal_of_an_account_is_a_result_with_its_reason()
    {
        await OnTheSharedDatabase();
        await Start();
        var (customer, deposits, cash) = ((await Customer()).Value, await Deposits(), await Cash());

        await Answers(_program.Post(Accounts, Account(NewRequest(), UnknownCustomer, "NZD", deposits)), """{"outcome":"refused","reason":"unknownCustomer"}""");
        await Answers(_program.Post(Accounts, Account(NewRequest(), customer, "NZD", LedgerFixtures.GlAccountNumber())), """{"outcome":"refused","reason":"unknownGlAccount"}""");
        await Answers(_program.Post(Accounts, Account(NewRequest(), customer, "NZD", cash)), """{"outcome":"refused","reason":"noSubledger"}""");
        await Answers(_program.Post(Accounts, Account(NewRequest(), customer, "USD", deposits)), """{"outcome":"refused","reason":"wrongCurrency","currency":"NZD"}""");
    }

    [Test]
    public async Task After_the_last_customer_number_a_customer_is_refused_with_its_reason()
    {
        await InFastForward();
        await SetCount(NumberSeries.Customer, 899_999);
        await Start();

        await Answers(_program.Post(Customers, Person(NewRequest())), """{"outcome":"refused","reason":"noCustomerNumberLeft"}""");
    }

    [TestCase("""{ "customerNumber": "C100001", "currency": "NZD", "glAccountNumber": "2010-NZD" }""", "requestId")]
    [TestCase("""{ "requestId": "a b", "customerNumber": "C100001", "currency": "NZD", "glAccountNumber": "2010-NZD" }""", "requestId")]
    [TestCase("""{ "requestId": "a-1", "customerNumber": "C10001", "currency": "NZD", "glAccountNumber": "2010-NZD" }""", "customerNumber")]
    [TestCase("""{ "requestId": "a-1", "customerNumber": "C100001", "currency": "XXX", "glAccountNumber": "2010-NZD" }""", "currency")]
    [TestCase("""{ "requestId": "a-1", "customerNumber": "C100001", "currency": "nzd", "glAccountNumber": "2010-NZD" }""", "currency")]
    [TestCase("""{ "requestId": "a-1", "customerNumber": "C100001", "currency": "NZD", "glAccountNumber": "2010-nzd" }""", "glAccountNumber")]
    [TestCase("""{ "requestId": "a-1", "customerNumber": "C100001", "currency": "NZD" }""", "glAccountNumber")]
    [TestCase("""{ "requestId": "a-1", "customerNumber": "C100001", "currency": "NZD", "glAccountNumber": "2010-NZD", "accountNumber": "99-0001-0500007-000" }""", "accountNumber")]
    public async Task An_account_outside_its_form_answers_400_and_none_is_opened(string body, string named)
    {
        await InFastForward();
        await Start();

        AssertInvalid(await _program.Post(Accounts, body), named);

        Assert.That(await Count(NumberSeries.Account), Is.Zero);
    }

    [Test]
    public async Task An_account_that_is_not_there_is_unknown_and_what_the_rule_does_not_read_answers_400()
    {
        await OnTheSharedDatabase();
        await Start();
        var number = (await Database.OpenAccount(Nzd, clock: Clock)).Value;
        var changed = $"{number[..14]}{(number[14] == '9' ? '0' : (char)(number[14] + 1))}{number[15..]}";

        await Answers(_program.Get($"{Accounts}/{number[..^3]}001"), """{"outcome":"unknownAccount"}""");
        foreach (var other in new[] { changed, $"98{number[2..]}", "abc" })
        {
            AssertInvalid(await _program.Get($"{Accounts}/{other}"), "accountNumber");
        }
    }

    [Test]
    public async Task With_no_business_date_each_opening_is_to_be_tried_again_later_and_each_read_gives_its_result()
    {
        await Empty();
        await Start();

        foreach (var (path, body) in Openings())
        {
            var (status, answer) = await _program.Post(path, body);
            Assert.That(status, Is.EqualTo(HttpStatusCode.ServiceUnavailable), answer);
            Assert.That(KindOf(answer), Is.EqualTo("unavailable"));
        }

        await Answers(_program.Get($"{Customers}/C100001"), """{"outcome":"unknownCustomer"}""");
        await Answers(_program.Get($"{Accounts}/99-0001-0500007-000"), """{"outcome":"unknownAccount"}""");
    }

    [Test]
    public async Task With_no_good_credential_each_answers_401_and_writes_nothing()
    {
        await InFastForward();
        await Start();
        _program.Client.DefaultRequestHeaders.Authorization = new("Bearer", "another0123456789abcdefghijklmnopqrs");

        var statuses = new List<HttpStatusCode>();
        foreach (var (path, body) in Openings())
        {
            statuses.Add((await _program.Post(path, body)).Status);
        }

        foreach (var path in new[] { $"{Customers}/C100001", $"{Accounts}/99-0001-0500007-000" })
        {
            statuses.Add((await _program.Get(path)).Status);
        }

        Assert.That(statuses, Has.Count.EqualTo(4).And.All.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await Count(NumberSeries.Customer), await Count(NumberSeries.Account)), Is.EqualTo((0, 0)));
    }

    /// <summary>One good request for each of the two routes that change something.</summary>
    private static (string Path, string Body)[] Openings() =>
    [
        (Customers, Person(NewRequest())),
        (Accounts, Account(NewRequest(), "C100001", "NZD", GlAccountNumber.Of("2010-NZD"))),
    ];

    private async Task Start() => _program = await OperatorRouteProgram.Start(Database.Core, Clock);

    private static string Person(RequestId request, string name = "Aroha Ngata") => $$"""{ "requestId": "{{request}}", "customerKind": "person", "name": "{{name}}" }""";

    private static string Account(RequestId request, string customer, string currency, GlAccountNumber glAccount) =>
        $$"""{ "requestId": "{{request}}", "customerNumber": "{{customer}}", "currency": "{{currency}}", "glAccountNumber": "{{glAccount}}" }""";

    private static async Task Answers(Task<(HttpStatusCode Status, string Body)> request, string body) => Assert.That(await request, Is.EqualTo((HttpStatusCode.OK, body)));

    private static void AssertReused((HttpStatusCode Status, string Body) answer)
    {
        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.Conflict), answer.Body);
        Assert.That(KindOf(answer.Body), Is.EqualTo("requestIdReused"));
    }

    private static void AssertInvalid((HttpStatusCode Status, string Body) answer, string named)
    {
        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.BadRequest), answer.Body);
        Assert.That(KindOf(answer.Body), Is.EqualTo("invalidRequest"));
        using var error = JsonDocument.Parse(answer.Body);
        Assert.That(error.RootElement.GetProperty("detail").GetString(), Does.Contain($"'{named}'"));
    }

    private static string? KindOf(string body)
    {
        using var error = JsonDocument.Parse(body);
        return error.RootElement.GetProperty("kind").GetString();
    }
}
