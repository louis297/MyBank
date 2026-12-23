using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Customers;
using MyBank.Channels.Frame;
using MyBank.Channels.Tests.Support;
using MyBank.Payments;
using MyBank.Payments.Store;
using MyBank.Payments.Tests.Support;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH10 R29: what the routes of the contract answer a corporate customer whose use of an account has ended, the same one when
/// it is given the account again, and the next one. The feed is that of CH8's test list, and is given to the first of two.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class WithdrawnAccountRoutesTests
{
    private const string SecondSecret = "second0123456789abcdefghijklmnopqrst";
    private const string Instruction =
        """{"instructionId":"pay-1","amount":{"amount":"60.00","currency":"NZD"},"payee":{"name":"Harbour Supplies Ltd","account":"06-0501-0987654-001"}}""";

    private readonly CannedBookingBackend _booking = new();
    private TestDatabase _database = null!;
    private ServedFeed _feed = null!;
    private string _second = string.Empty;

    [SetUp]
    public async Task ServeAFeedToTheFirst()
    {
        _database = await TestRun.SharedDatabase();
        _feed = await ServedFeed.OfFourDates(_database.Channels);
        await _feed.Run();
        _second = await MadeCustomer(_database.Channels);
    }

    [Test]
    public async Task After_the_end_every_route_answers_as_for_an_account_that_was_never_its_own_and_nothing_is_recorded()
    {
        await using var program = await Program();
        var cursor = (await Page(program, FrameProgram.Secret, "?limit=2")).Cursor;
        Assert.That(await Text(program, FrameProgram.Secret, Pay), Does.Contain("\"accepted\""));
        var before = await Recorded();
        Assert.That(before, Is.EqualTo((1, 1)));

        await Withdraw(_feed.Caller);

        foreach (var send in new Func<HttpRequestMessage>[]
        {
            () => Get($"entries?cursor={cursor}"),
            () => Get("statements/2026-12-06"),
            Pay,
            () => Post("return-instructions", $$"""{"instructionId":"ret-1","returnOf":"{{new string('a', 32)}}"}"""),
        })
        {
            Assert.That(await Error(program, FrameProgram.Secret, send), Is.EqualTo(await Error(program, SecondSecret, send)));
        }

        Assert.That(await Recorded(), Is.EqualTo(before));
        Assert.That(_booking.Asked, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Given_back_its_cursor_its_statement_and_the_answer_to_its_instruction_are_as_before()
    {
        await using var program = await Program();
        var all = (await Page(program, FrameProgram.Secret, string.Empty)).Entries;
        var cursor = (await Page(program, FrameProgram.Secret, "?limit=2")).Cursor;
        var statement = await Text(program, FrameProgram.Secret, () => Get("statements/2026-12-06"));
        var answer = await Text(program, FrameProgram.Secret, Pay);
        await Withdraw(_feed.Caller);
        await Error(program, FrameProgram.Secret, () => Get("entries"));

        await Give(_feed.Caller);

        Assert.That((await Page(program, FrameProgram.Secret, $"?cursor={cursor}")).Entries, Is.EqualTo(all.Skip(2)));
        Assert.That(await Text(program, FrameProgram.Secret, () => Get("statements/2026-12-06")), Is.EqualTo(statement));
        Assert.That(await Text(program, FrameProgram.Secret, Pay), Is.EqualTo(answer));
        Assert.That(_booking.Asked, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task The_next_corporate_customer_reads_the_whole_feed_with_the_same_entry_ids()
    {
        await using var program = await Program();
        var all = (await Page(program, FrameProgram.Secret, string.Empty)).Entries;
        Assert.That(all, Has.Count.EqualTo(5));
        await Withdraw(_feed.Caller);

        await Give(_second);

        Assert.That((await Page(program, SecondSecret, string.Empty)).Entries, Is.EqualTo(all));
        await Error(program, FrameProgram.Secret, () => Get("entries"));
    }

    private async Task Give(string customer) => Assert.That(
        await new AccountGiving(Contexts(_database.Channels), new FakeTimeProvider(Now)).Give(customer, _feed.Account, "test", CancellationToken.None),
        Is.EqualTo(GiveAccountOutcome.Given));

    private async Task Withdraw(string customer) => Assert.That(
        await new AccountWithdrawing(Contexts(_database.Channels), new FakeTimeProvider(Now), NullLogger<AccountWithdrawing>.Instance)
            .Withdraw(Guid.NewGuid().ToString("N"), customer, _feed.Account, "Given wrongly", "test", CancellationToken.None),
        Is.EqualTo(WithdrawAccountOutcome.Withdrawn));

    /// <summary>How many instructions and answers the payments module holds for the account.</summary>
    private async Task<(int Instructions, int Answers)> Recorded()
    {
        await using var context = PaymentsStore.Contexts(_database.Payments).Create();
        var ids = await context.Instructions.Where(row => row.AccountNumber == _feed.Account).Select(row => row.PaymentId).ToListAsync();
        return (ids.Count, await context.Answers.CountAsync(row => ids.Contains(row.PaymentId)));
    }

    private HttpRequestMessage Get(string route) => new(HttpMethod.Get, $"/v1/accounts/{_feed.Account}/{route}");

    private HttpRequestMessage Pay() => Post("payment-instructions", Instruction);

    private HttpRequestMessage Post(string route, string json) =>
        new(HttpMethod.Post, $"/v1/accounts/{_feed.Account}/{route}") { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static async Task<HttpResponseMessage> Send(FrameProgram program, string secret, Func<HttpRequestMessage> request)
    {
        using var message = request();
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        return await program.Client.SendAsync(message);
    }

    private static async Task<string> Text(FrameProgram program, string secret, Func<HttpRequestMessage> request)
    {
        using var response = await Send(program, secret, request);
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), text);
        return text;
    }

    /// <summary>The entry ids of a page, and its cursor.</summary>
    private async Task<(IReadOnlyList<string> Entries, string Cursor)> Page(FrameProgram program, string secret, string query)
    {
        using var page = JsonDocument.Parse(await Text(program, secret, () => Get($"entries{query}")));
        return (
            [.. page.RootElement.GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("entryId").GetString()!)],
            page.RootElement.GetProperty("cursor").GetString()!);
    }

    /// <summary>The body of a 404, <c>unknownAccount</c>, with no detail, without its trace id.</summary>
    private static async Task<string> Error(FrameProgram program, string secret, Func<HttpRequestMessage> request)
    {
        using var response = await Send(program, secret, request);
        var body = await Responses.IsError(response, HttpStatusCode.NotFound, "unknownAccount");
        Assert.That(body.TryGetProperty("detail", out _), Is.False);
        return body.GetRawText().Replace(body.GetProperty("traceId").GetString()!, string.Empty, StringComparison.Ordinal);
    }

    private Task<FrameProgram> Program() => FrameProgram.Start(
        _ => RouteTable.Routes,
        new CredentialsOfTest((_feed.Caller, FrameProgram.Secret), (_second, SecondSecret)),
        new Dictionary<string, string?> { ["ConnectionStrings:Channels"] = _database.Channels, ["ConnectionStrings:Payments"] = _database.Payments },
        builder =>
        {
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddChannelsStore(builder.Configuration);
            builder.Services.AddPayments(builder.Configuration, _ => _booking);
            builder.Services.AddPaymentsTaking();
        });
}
