using System.Net;
using System.Text;
using System.Text.Json;
using MyBank.Channels.Tests.Support;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R62: POST /operator/channels/feeds, with the table of Channels in the operator frame and a test database.</summary>
public class StartFeedRouteTests
{
    [Test]
    public async Task A_feed_is_started_under_the_name_of_the_credential_and_a_repeat_is_already_started()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var account = Account();

        var first = await Post(program, account, "NZD");
        var again = await Post(program, account, "NZD");

        Assert.That(first, Is.EqualTo((HttpStatusCode.OK, "started")));
        Assert.That(again, Is.EqualTo((HttpStatusCode.OK, "alreadyStarted")));
        var feed = await Feed(database.Channels, account);
        Assert.That(feed!.StartedBy, Is.EqualTo("ana"));
        await using var context = Contexts(database.Channels).Create();
        Assert.That(context.Feeds.Count(row => row.AccountNumber == account), Is.EqualTo(1));
    }

    [Test]
    public async Task The_same_account_in_another_currency_is_currency_differs()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var account = Account();
        await Post(program, account, "NZD");

        Assert.That(await Post(program, account, "USD"), Is.EqualTo((HttpStatusCode.OK, "currencyDiffers")));
    }

    [TestCase("9900010000045000", "NZD", "accountNumber")]
    [TestCase(null, "XXX", "currency")]
    [TestCase(null, "nzd", "currency")]
    public async Task A_value_outside_its_form_answers_400_with_a_detail_that_names_the_field(string? account, string currency, string field)
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        account ??= Account();

        using var response = await program.Client.PostAsync("/operator/channels/feeds", Body(account, currency));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("kind").GetString(), Is.EqualTo("invalidRequest"));
        Assert.That(body.RootElement.GetProperty("detail").GetString(), Does.Contain($"'{field}'"));
        Assert.That(await Feed(database.Channels, account), Is.Null);
    }

    [Test]
    public async Task With_no_good_credential_it_answers_401_and_starts_no_feed()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var account = Account();
        program.Client.DefaultRequestHeaders.Authorization = null;

        using var response = await program.Client.PostAsync("/operator/channels/feeds", Body(account, "NZD"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await Feed(database.Channels, account), Is.Null);
    }

    private static async Task<(HttpStatusCode Status, string? Outcome)> Post(OperatorRouteProgram program, string account, string currency)
    {
        var (status, outcome, _) = await program.Post("/operator/channels/feeds", $"{{\"accountNumber\": \"{account}\", \"currency\": \"{currency}\"}}");
        return (status, outcome);
    }

    private static StringContent Body(string account, string currency) =>
        new($"{{\"accountNumber\": \"{account}\", \"currency\": \"{currency}\"}}", Encoding.UTF8, "application/json");
}
