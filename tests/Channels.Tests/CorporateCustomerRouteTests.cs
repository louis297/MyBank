using System.Net;
using System.Text;
using System.Text.Json;
using MyBank.Channels.Tests.Support;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH3 R12: the two operator routes that make a corporate customer and give it an account, with the table of Channels in
/// the operator frame and a test database.
/// </summary>
public class CorporateCustomerRouteTests
{
    private const string Customers = "/operator/channels/corporate-customers";

    [Test]
    public async Task A_corporate_customer_is_made_under_the_name_of_the_credential_and_a_repeat_is_already_there()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var id = CustomerId();

        var first = await program.Post(Customers, Id(id));
        var again = await program.Post(Customers, Id(id));

        Assert.That((first.Status, first.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"made"}""")));
        Assert.That((again.Status, again.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"alreadyThere"}""")));
        Assert.That((await Customer(database.Channels, id))!.MadeBy, Is.EqualTo("ana"));
    }

    [TestCase("Harbour")]
    [TestCase("")]
    [TestCase(null)]
    public async Task Without_an_id_in_its_form_it_answers_400_and_names_the_field(string? id)
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);

        var (status, _, body) = await program.Post(Customers, id is null ? "{}" : Id(id));

        IsInvalid(status, body, "corporateCustomerId");
        Assert.That(await Customer(database.Channels, id ?? string.Empty), Is.Null);
    }

    [Test]
    public async Task An_account_is_given_and_a_repeat_is_already_given_and_another_is_told_nothing_of_the_first()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var customer = await MadeCustomer(database.Channels);
        var other = await MadeCustomer(database.Channels);
        var (account, feedId) = await StartedFeed(database.Channels);

        var first = await program.Post(Accounts(customer), Number(account));
        var again = await program.Post(Accounts(customer), Number(account));
        var another = await program.Post(Accounts(other), Number(account));

        Assert.That((first.Status, first.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"given"}""")));
        Assert.That((again.Status, again.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"alreadyGiven"}""")));
        Assert.That((another.Status, another.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"givenToAnother"}""")));
        var row = await Given(database.Channels, feedId);
        Assert.That((row!.CorporateCustomerId, row.GivenBy), Is.EqualTo((customer, "ana")));
    }

    [Test]
    public async Task No_feed_and_an_unknown_corporate_customer_are_results()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var customer = await MadeCustomer(database.Channels);

        var noFeed = await program.Post(Accounts(customer), Number(Account()));
        var unknown = await program.Post(Accounts("nobody-here"), Number(Account()));

        Assert.That((noFeed.Status, noFeed.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"noFeed"}""")));
        Assert.That((unknown.Status, unknown.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"unknownCorporateCustomer"}""")));
    }

    [Test]
    public async Task An_account_number_or_an_id_outside_its_form_answers_400_and_gives_nothing()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var customer = await MadeCustomer(database.Channels);
        var (account, feedId) = await StartedFeed(database.Channels);

        var number = await program.Post(Accounts(customer), Number("9900010000002000"));
        var id = await program.Post(Accounts("Harbour"), Number(account));

        IsInvalid(number.Status, number.Body, "accountNumber");
        IsInvalid(id.Status, id.Body, "corporateCustomerId");
        Assert.That(await Given(database.Channels, feedId), Is.Null);
    }

    [Test]
    public async Task With_no_good_credential_each_answers_401_and_writes_nothing()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var id = CustomerId();
        var customer = await MadeCustomer(database.Channels);
        var (account, feedId) = await StartedFeed(database.Channels);
        program.Client.DefaultRequestHeaders.Authorization = null;

        foreach (var (path, json) in new[] { (Customers, Id(id)), (Accounts(customer), Number(account)) })
        {
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await program.Client.PostAsync(path, content);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), path);
        }

        Assert.That(await Customer(database.Channels, id), Is.Null);
        Assert.That(await Given(database.Channels, feedId), Is.Null);
    }

    private static string Accounts(string id) => $"{Customers}/{id}/accounts";

    private static string Id(string id) => $"{{\"corporateCustomerId\": \"{id}\"}}";

    private static string Number(string account) => $"{{\"accountNumber\": \"{account}\"}}";

    private static void IsInvalid(HttpStatusCode status, string body, string name)
    {
        Assert.That(status, Is.EqualTo(HttpStatusCode.BadRequest), body);
        using var json = JsonDocument.Parse(body);
        Assert.That(json.RootElement.GetProperty("kind").GetString(), Is.EqualTo("invalidRequest"));
        Assert.That(json.RootElement.GetProperty("detail").GetString(), Does.Contain($"'{name}'"));
    }
}
