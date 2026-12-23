using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Customers;
using MyBank.Channels.Domain;
using MyBank.Channels.Frame;
using MyBank.Channels.Tests.Support;
using MyBank.Payments;
using MyBank.Payments.Tests.Support;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH10 R27 and R29: what the routes of the contract answer of an account whose feed is withdrawn, and of the feed that
/// replaces it.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class WithdrawnFeedRoutesTests
{
    private readonly CannedBookingBackend _booking = new();
    private TestDatabase _database = null!;
    private string _caller = string.Empty;
    private string _account = string.Empty;
    private int _first;

    [SetUp]
    public async Task GiveAFeedThatIsWithdrawnThen()
    {
        _database = await TestRun.SharedDatabase();
        _caller = await MadeCustomer(_database.Channels);
        (_account, _first) = await StartedFeed(_database.Channels, "USD");
        await Give();
    }

    [Test]
    public async Task Every_route_answers_unknown_account_for_a_withdrawn_feed_that_is_given_to_the_caller()
    {
        await using var program = await Program();
        Assert.That((await program.Client.GetAsync($"/v1/accounts/{_account}/entries")).StatusCode, Is.EqualTo(HttpStatusCode.OK), "it is the caller's before");
        await Withdrawn(_database.Channels, _account);

        foreach (var send in new Func<Task<HttpResponseMessage>>[]
        {
            () => program.Client.GetAsync($"/v1/accounts/{_account}/entries"),
            () => program.Client.GetAsync($"/v1/accounts/{_account}/entries?cursor={Cursor.Write(Place.Start(_first))}"),
            () => program.Client.GetAsync($"/v1/accounts/{_account}/statements/2026-12-05"),
            () => Post(program, $"/v1/accounts/{_account}/payment-instructions", """{"instructionId":"pay-1","amount":{"amount":"600.00","currency":"USD"},"payee":{"name":"Harbour Supplies Ltd","account":"06-0501-0987654-001"}}"""),
            () => Post(program, $"/v1/accounts/{_account}/return-instructions", """{"instructionId":"ret-1","returnOf":"0123456789abcdef0123456789abcdef"}"""),
        })
        {
            using var response = await send();
            var body = await Responses.IsError(response, HttpStatusCode.NotFound, "unknownAccount");
            Assert.That(body.TryGetProperty("detail", out _), Is.False);
        }

        Assert.That(_booking.Asked, Is.Empty);
    }

    [Test]
    public async Task The_feed_that_replaces_it_is_the_callers_once_it_is_given_and_knows_no_cursor_of_the_withdrawn_one()
    {
        await using var program = await Program();
        await Withdrawn(_database.Channels, _account);
        var second = await StartedAgain(_database.Channels, _account);
        var backend = new CannedBackend();
        backend.Account(_account).Credit("1", 100m).Debit("2", 30m);
        await IntakeRunTests.Run(_database.Channels, backend, second);

        using (var before = await program.Client.GetAsync($"/v1/accounts/{_account}/entries"))
        {
            await Responses.IsError(before, HttpStatusCode.NotFound, "unknownAccount");
        }

        await Give();

        using var response = await program.Client.GetAsync($"/v1/accounts/{_account}/entries");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var page = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(page.RootElement.GetProperty("entries").GetArrayLength(), Is.EqualTo(2));
        using var withdrawn = await program.Client.GetAsync($"/v1/accounts/{_account}/entries?cursor={Cursor.Write(Place.Start(_first))}");
        await Responses.IsError(withdrawn, HttpStatusCode.BadRequest, "unknownCursor");
    }

    private async Task Give() => Assert.That(
        await new AccountGiving(Contexts(_database.Channels), new FakeTimeProvider(Now)).Give(_caller, _account, "test", CancellationToken.None),
        Is.EqualTo(GiveAccountOutcome.Given));

    private static async Task<HttpResponseMessage> Post(FrameProgram program, string path, string json)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        return await program.Client.PostAsync(path, content);
    }

    private Task<FrameProgram> Program() => FrameProgram.Start(
        _ => RouteTable.Routes,
        new CredentialsOfTest((_caller, FrameProgram.Secret)),
        new Dictionary<string, string?> { ["ConnectionStrings:Channels"] = _database.Channels, ["ConnectionStrings:Payments"] = _database.Payments },
        builder =>
        {
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddChannelsStore(builder.Configuration);
            builder.Services.AddPayments(builder.Configuration, _ => _booking);
            builder.Services.AddPaymentsTaking();
        });
}
