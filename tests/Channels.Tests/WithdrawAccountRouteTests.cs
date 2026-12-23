using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Customers;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH10 R28 and R39: POST /operator/channels/corporate-customers/{corporateCustomerId}/withdrawn-accounts, with the table of
/// Channels in the operator frame and a test database.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class WithdrawAccountRouteTests
{
    private readonly string _request = Guid.NewGuid().ToString("N");
    private string _store = string.Empty;
    private string _customer = string.Empty;
    private string _account = string.Empty;
    private int _feedId;

    [SetUp]
    public async Task GiveAnAccount()
    {
        _store = (await TestRun.SharedDatabase()).Channels;
        _customer = await MadeCustomer(_store);
        (_account, _feedId) = await StartedFeed(_store);
        await new AccountGiving(Contexts(_store), new FakeTimeProvider(Now)).Give(_customer, _account, "test", CancellationToken.None);
    }

    [Test]
    public async Task A_giving_ends_under_the_name_of_the_credential_and_a_repeat_gets_the_same()
    {
        await using var program = await OperatorRouteProgram.Start(_store);

        var first = await program.Post(Path(_customer), Body());
        var again = await program.Post(Path(_customer), Body());

        Assert.That((first.Status, first.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"withdrawn"}""")));
        Assert.That((again.Status, again.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"withdrawn"}""")));
        var row = (await Ends()).Single();
        Assert.That((row.RequestId, row.Reason, row.WithdrawnBy), Is.EqualTo((_request, "Given to the wrong corporate customer", "ana")));
    }

    [Test]
    public async Task Not_given_and_an_unknown_corporate_customer_are_results()
    {
        await using var program = await OperatorRouteProgram.Start(_store);

        var notGiven = await program.Post(Path(await MadeCustomer(_store)), Body());
        var unknown = await program.Post(Path("nobody-here"), Body());

        Assert.That((notGiven.Status, notGiven.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"notGiven"}""")));
        Assert.That((unknown.Status, unknown.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"unknownCorporateCustomer"}""")));
        Assert.That(await Ends(), Is.Empty);
    }

    [Test]
    public async Task Other_content_under_the_request_id_answers_409_with_no_detail()
    {
        await using var program = await OperatorRouteProgram.Start(_store);
        await program.Post(Path(_customer), Body());

        var (status, _, body) = await program.Post(Path(_customer), Body(reason: "Another reason"));

        Assert.That(status, Is.EqualTo(HttpStatusCode.Conflict), body);
        using var json = JsonDocument.Parse(body);
        Assert.That(json.RootElement.GetProperty("kind").GetString(), Is.EqualTo("requestIdReused"));
        Assert.That(json.RootElement.TryGetProperty("detail", out _), Is.False);
    }

    [TestCase("corporateCustomerId")]
    [TestCase("requestId")]
    [TestCase("accountNumber")]
    [TestCase("reason")]
    public async Task A_value_outside_its_form_answers_400_names_it_and_ends_nothing(string name)
    {
        await using var program = await OperatorRouteProgram.Start(_store);
        var body = JsonSerializer.Serialize(new
        {
            requestId = name == "requestId" ? "a_b" : _request,
            accountNumber = name == "accountNumber" ? "9900010000002000" : _account,
            reason = name == "reason" ? new string('x', 141) : "Given wrongly",
        });

        var (status, _, answer) = await program.Post(Path(name == "corporateCustomerId" ? "Local" : _customer), body);

        Assert.That(status, Is.EqualTo(HttpStatusCode.BadRequest), answer);
        using var json = JsonDocument.Parse(answer);
        Assert.That(json.RootElement.GetProperty("kind").GetString(), Is.EqualTo("invalidRequest"));
        Assert.That(json.RootElement.GetProperty("detail").GetString(), Does.Contain($"'{name}'"));
        Assert.That(await Ends(), Is.Empty);
    }

    [Test]
    public async Task With_no_good_credential_it_answers_401_and_ends_nothing()
    {
        await using var program = await OperatorRouteProgram.Start(_store);
        program.Client.DefaultRequestHeaders.Authorization = null;

        using var content = new StringContent(Body(), Encoding.UTF8, "application/json");
        using var response = await program.Client.PostAsync(Path(_customer), content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await Ends(), Is.Empty);
    }

    private static string Path(string customer) => $"/operator/channels/corporate-customers/{customer}/withdrawn-accounts";

    private string Body(string reason = "Given to the wrong corporate customer") => JsonSerializer.Serialize(new { requestId = _request, accountNumber = _account, reason });

    private async Task<IReadOnlyList<AccountWithdrawalRecord>> Ends()
    {
        await using var context = Contexts(_store).Create();
        return await context.AccountWithdrawals.AsNoTracking().Where(row => row.FeedId == _feedId).ToListAsync();
    }
}
