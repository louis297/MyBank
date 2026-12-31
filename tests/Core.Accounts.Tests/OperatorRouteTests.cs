using System.Net;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Testing;
using ProductCode = MyBank.Core.Products.Domain.ProductCode;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL2 R16 and PE1 R21: the four operator routes of customers and accounts, in the operator frame. Ana is the operator.</summary>
public sealed class OperatorRouteTests : OperatorRouteFixture
{
    private const string Customers = "/operator/core/customers";
    private const string Accounts = "/operator/core/accounts";
    private const string UnknownCustomer = "C000004";

    [Test]
    public async Task The_first_customer_and_its_first_accounts_are_opened_and_read()
    {
        await InFastForward();
        await Start();
        var (deposits, inNzd) = (await Deposits(), NewRequest());
        var (savings, plain) = (await Savings(deposits), await Product(under: deposits));

        await Answers(Program.Post(Customers, Person(NewRequest())), """{"outcome":"opened","customerNumber":"C100001"}""");
        await Answers(
            Program.Get($"{Customers}/C100001"),
            """{"outcome":"found","customerNumber":"C100001","customerKind":"person","name":"Aroha Ngata","openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z","accounts":[]}""");

        await Answers(Program.Post(Accounts, Account(inNzd, "C100001", savings)), """{"outcome":"opened","accountNumber":"99-0001-0500007-000"}""");
        await Answers(Program.Post(Accounts, Account(NewRequest(), "C100001", plain)), """{"outcome":"opened","accountNumber":"99-0001-0500015-000"}""");
        await Answers(
            Program.Get($"{Customers}/C100001"),
            $$"""{"outcome":"found","customerNumber":"C100001","customerKind":"person","name":"Aroha Ngata","openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z","accounts":[{"accountNumber":"99-0001-0500007-000","productCode":"{{savings}}","currency":"NZD","openedDate":"2027-03-01"},{"accountNumber":"99-0001-0500015-000","productCode":"{{plain}}","currency":"NZD","openedDate":"2027-03-01"}]}""");
        var id = (await AccountRows(inNzd)).Single().AccountId;
        await Answers(
            Program.Get($"{Accounts}/99-0001-0500007-000"),
            $$$"""{"outcome":"found","accountNumber":"99-0001-0500007-000","accountId":"{{{id}}}","customerNumber":"C100001","productCode":"{{{savings}}}","currency":"NZD","glAccountNumber":"{{{deposits}}}","openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z","accountState":"open","unusedSinceDate":"2027-03-01","balance":{"amount":"0.00","currency":"NZD"},"amountOnHold":{"amount":"0.00","currency":"NZD"},"availableBalance":{"amount":"0.00","currency":"NZD"},"lastLineNumber":0}""");
    }

    /// <summary>MG3 R30.</summary>
    [Test]
    public async Task A_customer_that_was_taken_on_is_read_with_the_batch_that_brought_it()
    {
        await InFastForward();
        await Start();
        await Database.TakeOnCustomer("C000001", Aroha, Clock);

        await Answers(
            Program.Get($"{Customers}/C000001"),
            """{"outcome":"found","customerNumber":"C000001","customerKind":"person","name":"Aroha Ngata","openedDate":"2027-03-01","openedBy":"test-fixture","openedDateTime":"2027-03-01T02:00:00Z","takenOnBatchNumber":1,"accounts":[]}""");
    }

    /// <summary>PE5 R17.</summary>
    [Test]
    public async Task An_open_account_whose_product_sets_a_dormancy_period_is_read_with_its_dormancy_date()
    {
        await InNovember();
        await Start();
        var account = await UnderAPeriodOf(365);

        Assert.That((await Program.Get($"{Accounts}/{account}")).Body, Does.Contain("""accountState":"open","unusedSinceDate":"2026-11-01","dormancyDate":"2027-11-01","balance":"""));

        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));

        Assert.That((await Program.Get($"{Accounts}/{account}")).Body, Does.Contain("""accountState":"dormant","unusedSinceDate":"2026-11-01","balance":"""));
    }

    /// <summary>PE1 R18.</summary>
    [Test]
    public async Task An_account_of_CL_is_read_with_no_product()
    {
        await InFastForward();
        await Start();
        var (customer, request) = (await Customer(), NewRequest());
        var number = await AnAccountOfCl(customer, await Deposits(), request);

        var account = await Program.Get($"{Accounts}/{number}");
        Assert.That(account.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(account.Body, Does.StartWith("""{"outcome":"found",""").And.Not.Contain("productCode"));
        var read = await Program.Get($"{Customers}/{customer}");
        Assert.That(read.Body, Does.EndWith($$""","accounts":[{"accountNumber":"{{number}}","currency":"NZD","openedDate":"2027-03-01"}]}"""));
        AssertReused(await Program.Post(Accounts, Account(request, customer.Value, await Product())));
    }

    [Test]
    public async Task A_customer_is_opened_once_for_a_request_id()
    {
        await OnTheSharedDatabase();
        await Start();
        var request = NewRequest();

        var opened = await Program.Post(Customers, Person(request));
        var row = (await CustomerRows(request)).Single();

        Assert.That(opened, Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"opened","customerNumber":"{{row.CustomerNumber}}"}""")));
        Assert.That((row.OpenedBy, row.Content()), Is.EqualTo(("ana", Aroha)));
        await Answers(Program.Post(Customers, Person(request)), $$"""{"outcome":"alreadyOpened","customerNumber":"{{row.CustomerNumber}}"}""");
        AssertReused(await Program.Post(Customers, Person(request, "Another Name")));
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

        AssertInvalid(await Program.Post(Customers, body.Replace("*", $"{NewRequest()}", StringComparison.Ordinal).Replace("140+", new string('a', 141), StringComparison.Ordinal)), named);

        Assert.That(await Count(NumberSeries.Customer), Is.Zero);
    }

    [Test]
    public async Task A_customer_that_is_not_there_is_unknown_and_a_number_outside_its_form_answers_400()
    {
        await OnTheSharedDatabase();
        await Start();

        await Answers(Program.Get($"{Customers}/{UnknownCustomer}"), """{"outcome":"unknownCustomer"}""");
        AssertInvalid(await Program.Get($"{Customers}/C10001"), "customerNumber");
        AssertInvalid(await Program.Get($"{Customers}/c100001"), "customerNumber");
    }

    [Test]
    public async Task An_account_is_opened_once_for_a_request_id()
    {
        await OnTheSharedDatabase();
        await Start();
        var (request, customer, product) = (NewRequest(), await Customer(), await Product());

        var opened = await Program.Post(Accounts, Account(request, customer.Value, product));
        var row = (await AccountRows(request)).Single();

        Assert.That(opened, Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"opened","accountNumber":"{{row.AccountNumber}}"}""")));
        Assert.That(row.OpenedBy, Is.EqualTo("ana"));
        await Answers(Program.Post(Accounts, Account(request, customer.Value, product)), $$"""{"outcome":"alreadyOpened","accountNumber":"{{row.AccountNumber}}"}""");
        AssertReused(await Program.Post(Accounts, Account(request, UnknownCustomer, product)));
        AssertReused(await Program.Post(Accounts, Account(request, customer.Value, await Product())));
        Assert.That(await AccountRows(request), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Each_refusal_of_an_account_is_a_result_with_its_reason()
    {
        await OnTheSharedDatabase();
        await Start();
        var (customer, product) = ((await Customer()).Value, await Product());

        await Answers(Program.Post(Accounts, Account(NewRequest(), UnknownCustomer, product)), """{"outcome":"refused","reason":"unknownCustomer"}""");
        await Answers(Program.Post(Accounts, Account(NewRequest(), customer, ProductsFixtures.ProductCode())), """{"outcome":"refused","reason":"unknownProduct"}""");
    }

    [Test]
    public async Task After_the_last_customer_number_a_customer_is_refused_with_its_reason()
    {
        await InFastForward();
        await SetCount(NumberSeries.Customer, 899_999);
        await Start();

        await Answers(Program.Post(Customers, Person(NewRequest())), """{"outcome":"refused","reason":"noCustomerNumberLeft"}""");
    }

    [TestCase("""{ "customerNumber": "C100001", "productCode": "SNZD" }""", "requestId")]
    [TestCase("""{ "requestId": "a b", "customerNumber": "C100001", "productCode": "SNZD" }""", "requestId")]
    [TestCase("""{ "requestId": "a-1", "customerNumber": "C10001", "productCode": "SNZD" }""", "customerNumber")]
    [TestCase("""{ "requestId": "a-1", "customerNumber": "C100001" }""", "productCode")]
    [TestCase("""{ "requestId": "a-1", "customerNumber": "C100001", "productCode": "snzd" }""", "productCode")]
    [TestCase("""{ "requestId": "a-1", "customerNumber": "C100001", "productCode": "SNZD", "currency": "NZD" }""", "currency")]
    [TestCase("""{ "requestId": "a-1", "customerNumber": "C100001", "productCode": "SNZD", "glAccountNumber": "2010-NZD" }""", "glAccountNumber")]
    [TestCase("""{ "requestId": "a-1", "customerNumber": "C100001", "productCode": "SNZD", "accountNumber": "99-0001-0500007-000" }""", "accountNumber")]
    public async Task An_account_outside_its_form_answers_400_and_none_is_opened(string body, string named)
    {
        await InFastForward();
        await Start();

        AssertInvalid(await Program.Post(Accounts, body), named);

        Assert.That(await Count(NumberSeries.Account), Is.Zero);
    }

    [Test]
    public async Task An_account_that_is_not_there_is_unknown_and_what_the_rule_does_not_read_answers_400()
    {
        await OnTheSharedDatabase();
        await Start();
        var number = (await Database.OpenAccount(Nzd, clock: Clock)).Value;
        var changed = $"{number[..14]}{(number[14] == '9' ? '0' : (char)(number[14] + 1))}{number[15..]}";

        await Answers(Program.Get($"{Accounts}/{number[..^3]}001"), """{"outcome":"unknownAccount"}""");
        foreach (var other in new[] { changed, $"98{number[2..]}", "abc" })
        {
            AssertInvalid(await Program.Get($"{Accounts}/{other}"), "accountNumber");
        }
    }

    [Test]
    public async Task With_no_business_date_each_opening_is_to_be_tried_again_later_and_each_read_gives_its_result()
    {
        await Empty();
        await Start();

        foreach (var (path, body) in Openings())
        {
            AssertError(await Program.Post(path, body), HttpStatusCode.ServiceUnavailable, "unavailable");
        }

        await Answers(Program.Get($"{Customers}/C100001"), """{"outcome":"unknownCustomer"}""");
        await Answers(Program.Get($"{Accounts}/99-0001-0500007-000"), """{"outcome":"unknownAccount"}""");
    }

    [Test]
    public async Task With_no_good_credential_each_answers_401_and_writes_nothing()
    {
        await InFastForward();
        await Start();
        WithNoGoodCredential();

        var statuses = new List<HttpStatusCode>();
        foreach (var (path, body) in Openings())
        {
            statuses.Add((await Program.Post(path, body)).Status);
        }

        foreach (var path in new[] { $"{Customers}/C100001", $"{Accounts}/99-0001-0500007-000" })
        {
            statuses.Add((await Program.Get(path)).Status);
        }

        Assert.That(statuses, Has.Count.EqualTo(4).And.All.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await Count(NumberSeries.Customer), await Count(NumberSeries.Account)), Is.EqualTo((0, 0)));
    }

    /// <summary>One good request for each of the two routes that change something.</summary>
    private static (string Path, string Body)[] Openings() =>
    [
        (Customers, Person(NewRequest())),
        (Accounts, Account(NewRequest(), "C100001", ProductCode.Of("SNZD"))),
    ];

    private static string Person(RequestId request, string name = "Aroha Ngata") => $$"""{ "requestId": "{{request}}", "customerKind": "person", "name": "{{name}}" }""";

    private static string Account(RequestId request, string customer, ProductCode product) =>
        $$"""{ "requestId": "{{request}}", "customerNumber": "{{customer}}", "productCode": "{{product}}" }""";

    private static void AssertReused((HttpStatusCode Status, string Body) answer) => AssertError(answer, HttpStatusCode.Conflict, "requestIdReused");
}
