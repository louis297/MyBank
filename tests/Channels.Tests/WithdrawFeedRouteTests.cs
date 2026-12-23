using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH10 R25 and R39: POST /operator/channels/withdrawn-feeds, with the table of Channels in the operator frame and a test database.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class WithdrawFeedRouteTests
{
    private const string Path = "/operator/channels/withdrawn-feeds";

    private readonly string _request = Guid.NewGuid().ToString("N");
    private string _store = string.Empty;
    private string _account = string.Empty;
    private int _feedId;

    [SetUp]
    public async Task StartAFeed()
    {
        _store = (await TestRun.SharedDatabase()).Channels;
        (_account, _feedId) = await StartedFeed(_store);
    }

    [Test]
    public async Task A_feed_is_withdrawn_under_the_name_of_the_credential_and_a_repeat_gets_the_same()
    {
        await using var program = await OperatorRouteProgram.Start(_store);

        var first = await program.Post(Path, Body());
        var again = await program.Post(Path, Body());

        Assert.That((first.Status, first.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"withdrawn"}""")));
        Assert.That((again.Status, again.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"withdrawn"}""")));
        var row = (await Withdrawals()).Single();
        Assert.That((row.FeedId, row.RequestId, row.Reason, row.WithdrawnBy), Is.EqualTo((_feedId, _request, "Started in NZD, the account is in USD", "ana")));
    }

    [Test]
    public async Task No_feed_and_one_that_has_agreed_are_results()
    {
        await using var program = await OperatorRouteProgram.Start(_store);
        var backend = new CannedBackend();
        backend.Account(_account);
        await IntakeRunTests.Run(_store, backend, _feedId);

        var noFeed = await program.Post(Path, Body(account: Account()));
        var agreed = await program.Post(Path, Body());

        Assert.That((noFeed.Status, noFeed.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"noFeed"}""")));
        Assert.That((agreed.Status, agreed.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"hasAgreed"}""")));
        Assert.That(await Withdrawals(), Is.Empty);
    }

    [Test]
    public async Task Other_content_under_the_request_id_answers_409_with_no_detail()
    {
        await using var program = await OperatorRouteProgram.Start(_store);
        await program.Post(Path, Body());

        var (status, _, body) = await program.Post(Path, Body(reason: "Another reason"));

        Assert.That(status, Is.EqualTo(HttpStatusCode.Conflict), body);
        using var json = JsonDocument.Parse(body);
        Assert.That(json.RootElement.GetProperty("kind").GetString(), Is.EqualTo("requestIdReused"));
        Assert.That(json.RootElement.TryGetProperty("detail", out _), Is.False);
    }

    [TestCase("reason", null)]
    [TestCase("reason", "")]
    [TestCase("reason", "141")]
    [TestCase("requestId", "a_b")]
    [TestCase("accountNumber", "9900010000045000")]
    [TestCase("currency", "NZD")]
    public async Task A_body_outside_its_form_answers_400_names_the_field_and_withdraws_nothing(string field, string? value)
    {
        await using var program = await OperatorRouteProgram.Start(_store);
        var fields = new Dictionary<string, string> { ["requestId"] = _request, ["accountNumber"] = _account, ["reason"] = "Started wrongly" };
        if (value is null)
        {
            fields.Remove(field);
        }
        else
        {
            fields[field] = value == "141" ? new string('x', 141) : value;
        }

        var (status, _, body) = await program.Post(Path, JsonSerializer.Serialize(fields));

        Assert.That(status, Is.EqualTo(HttpStatusCode.BadRequest), body);
        using var json = JsonDocument.Parse(body);
        Assert.That(json.RootElement.GetProperty("kind").GetString(), Is.EqualTo("invalidRequest"));
        Assert.That(json.RootElement.GetProperty("detail").GetString(), Does.Contain($"'{field}'"));
        Assert.That(await Withdrawals(), Is.Empty);
    }

    [Test]
    public async Task With_no_good_credential_it_answers_401_and_withdraws_nothing()
    {
        await using var program = await OperatorRouteProgram.Start(_store);
        program.Client.DefaultRequestHeaders.Authorization = null;

        using var content = new StringContent(Body(), Encoding.UTF8, "application/json");
        using var response = await program.Client.PostAsync(Path, content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await Withdrawals(), Is.Empty);
    }

    private string Body(string? account = null, string reason = "Started in NZD, the account is in USD") =>
        JsonSerializer.Serialize(new { requestId = _request, accountNumber = account ?? _account, reason });

    private async Task<IReadOnlyList<FeedWithdrawalRecord>> Withdrawals()
    {
        await using var context = Contexts(_store).Create();
        return await context.FeedWithdrawals.AsNoTracking().Where(row => row.AccountNumber == _account).ToListAsync();
    }
}
