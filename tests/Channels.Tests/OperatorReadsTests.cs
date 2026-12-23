using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Customers;
using MyBank.Channels.Feeds;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.ServedFeed;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH10 R17 to R19 and R39: the two reads of Channels for an operator, by their use cases and by their routes, each on a
/// database of its own: they give every row.
/// </summary>
public class OperatorReadsTests
{
    private const string FeedsPath = "/operator/channels/feeds";
    private const string CustomersPath = "/operator/channels/corporate-customers";
    private const string At = "2026-12-22T09:30:00Z";

    [Test]
    public async Task An_empty_store_is_answered_with_empty_lists()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);

        Assert.That(await Get(program, FeedsPath), Is.EqualTo("""{"feeds":[]}"""));
        Assert.That(await Get(program, CustomersPath), Is.EqualTo("""{"corporateCustomers":[]}"""));
    }

    [Test]
    public async Task Every_feed_is_there_live_or_withdrawn_by_account_number_and_then_by_its_number()
    {
        await using var database = await TestRun.FreshDatabase();
        var agreed = await OfFourDates(database.Channels, caller: await Made(database.Channels, "harbour-traders"));
        await agreed.Run();
        var (replaced, withdrawnId) = await StartedFeed(database.Channels);
        await Stopped(database.Channels, withdrawnId, "itemCurrency", "fineract", "J5120");
        await Withdrawn(database.Channels, replaced);
        var replacingId = await StartedAgain(database.Channels, replaced, "USD");
        await Stopped(database.Channels, replacingId, "balanceDiffers", null, null);
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var before = await EveryRow(database.Channels);

        using var body = JsonDocument.Parse(await Get(program, FeedsPath));

        Assert.That(await EveryRow(database.Channels), Is.EqualTo(before));
        Assert.That(body.RootElement.EnumerateObject().Select(field => field.Name), Is.EqualTo(new[] { "feeds" }));
        var expected = new Dictionary<int, (string Account, string Json)>
        {
            [agreed.FeedId] = (agreed.Account,
                $$$"""{"feedId":{{{agreed.FeedId}}},"accountNumber":"{{{agreed.Account}}}","currency":"NZD","startedBy":"test","startedDateTime":"{{{At}}}","lastSequenceNumber":5,"servingLimit":5,"lastStatementBalance":{"amount":"125.00","currency":"NZD"},"checkedDateTime":"{{{At}}}","nextStatementDate":"2026-12-08","givenTo":"harbour-traders"}"""),
            [withdrawnId] = (replaced,
                $$$"""{"feedId":{{{withdrawnId}}},"accountNumber":"{{{replaced}}}","currency":"NZD","startedBy":"test","startedDateTime":"{{{At}}}","lastSequenceNumber":0,"servingLimit":0,"lastStatementBalance":{"amount":"0.00","currency":"NZD"},"stopped":{"sinceDateTime":"{{{At}}}","reason":"itemCurrency","item":{"backend":"fineract","id":"J5120"}},"withdrawn":{"by":"test","dateTime":"{{{At}}}","reason":"Started wrongly"}}"""),
            [replacingId] = (replaced,
                $$$"""{"feedId":{{{replacingId}}},"accountNumber":"{{{replaced}}}","currency":"USD","startedBy":"test","startedDateTime":"{{{At}}}","lastSequenceNumber":0,"servingLimit":0,"lastStatementBalance":{"amount":"0.00","currency":"USD"},"stopped":{"sinceDateTime":"{{{At}}}","reason":"balanceDiffers"},"replaces":{{{withdrawnId}}}}"""),
        };
        Assert.That(
            body.RootElement.GetProperty("feeds").EnumerateArray().Select(feed => feed.GetRawText()),
            Is.EqualTo(expected.OrderBy(feed => feed.Value.Account, StringComparer.Ordinal).ThenBy(feed => feed.Key).Select(feed => feed.Value.Json)));
    }

    [Test]
    public async Task With_the_feeds_come_the_latest_accepted_business_date_and_where_the_bank_is_held()
    {
        await using var database = await TestRun.FreshDatabase();
        await using (var context = Contexts(database.Channels).Create())
        {
            context.AcceptedBusinessDates.AddRange(new[] { 7, 8, 6 }.Select(day => new AcceptedBusinessDateRecord { BusinessDate = December(day), AcceptedAt = Now }));
            context.BusinessDateJumps.Add(new BusinessDateJumpRecord { FromDate = December(6), ToDate = December(30), SeenAt = Now, EndedAt = Now });
            await context.SaveChangesAsync();
        }

        await using var program = await OperatorRouteProgram.Start(database.Channels);
        Assert.That(await Get(program, FeedsPath), Is.EqualTo("""{"acceptedBusinessDate":"2026-12-08","feeds":[]}"""));

        await using (var context = Contexts(database.Channels).Create())
        {
            context.BusinessDateJumps.Add(new BusinessDateJumpRecord { FromDate = December(8), ToDate = BusinessDate.Of(2027, 1, 1), SeenAt = Now.AddMinutes(5) });
            await context.SaveChangesAsync();
        }

        Assert.That(
            await Get(program, FeedsPath),
            Is.EqualTo("""{"acceptedBusinessDate":"2026-12-08","heldBusinessDate":"2027-01-01","heldSinceDateTime":"2026-12-22T09:35:00Z","feeds":[]}"""));

        await using (var context = Contexts(database.Channels).Create())
        {
            await context.BusinessDateJumps.Where(jump => jump.EndedAt == null).ExecuteUpdateAsync(set => set.SetProperty(jump => jump.EndedAt, Now.AddMinutes(6)));
        }

        Assert.That(await Get(program, FeedsPath), Is.EqualTo("""{"acceptedBusinessDate":"2026-12-08","feeds":[]}"""));
    }

    [Test]
    public async Task Every_corporate_customer_is_there_with_the_accounts_that_it_may_use_now()
    {
        await using var database = await TestRun.FreshDatabase();
        await Made(database.Channels, "harbour-traders");
        await Made(database.Channels, "coastal-freight");
        var first = await Empty(database.Channels, "USD", "harbour-traders");
        var second = await Empty(database.Channels, caller: "harbour-traders");
        var ended = await Empty(database.Channels, caller: "harbour-traders");
        Assert.That(
            await new AccountWithdrawing(Contexts(database.Channels), new FakeTimeProvider(Now), new ListLogger<AccountWithdrawing>())
                .Withdraw("end-1", "harbour-traders", ended.Account, "No longer theirs", "test", CancellationToken.None),
            Is.EqualTo(WithdrawAccountOutcome.Withdrawn));
        var ofWithdrawnFeed = await Empty(database.Channels, caller: "harbour-traders");
        await Withdrawn(database.Channels, ofWithdrawnFeed.Account);
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var before = await EveryRow(database.Channels);

        var body = await Get(program, CustomersPath);

        Assert.That(await EveryRow(database.Channels), Is.EqualTo(before));
        var accounts = new[] { (first.Account, Currency: "USD"), (second.Account, Currency: "NZD") }
            .OrderBy(account => account.Account, StringComparer.Ordinal)
            .Select(account => $$"""{"accountNumber":"{{account.Account}}","currency":"{{account.Currency}}","givenBy":"test","givenDateTime":"{{At}}"}""");
        Assert.That(body, Is.EqualTo(
            $$"""{"corporateCustomers":[{"corporateCustomerId":"coastal-freight","madeBy":"test","madeDateTime":"{{At}}","accounts":[]},{"corporateCustomerId":"harbour-traders","madeBy":"test","madeDateTime":"{{At}}","accounts":[{{string.Join(',', accounts)}}]}]}"""));

        // The feed of a giving that lets nobody in is given to nobody.
        using var feeds = JsonDocument.Parse(await Get(program, FeedsPath));
        Assert.That(
            feeds.RootElement.GetProperty("feeds").EnumerateArray().Where(feed => feed.TryGetProperty("givenTo", out _)).Select(feed => feed.GetProperty("accountNumber").GetString()),
            Is.EquivalentTo(new[] { first.Account, second.Account }));
    }

    [TestCase(FeedsPath)]
    [TestCase(CustomersPath)]
    public async Task Without_a_good_credential_a_read_answers_401(string path)
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        program.Client.DefaultRequestHeaders.Authorization = null;

        using var response = await program.Client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    private static async Task<string> Get(OperatorRouteProgram program, string path)
    {
        var (status, _, body) = await program.Get(path);
        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
        return body;
    }

    private static async Task<string> Made(string connectionString, string customer)
    {
        await new CorporateCustomerMaking(Contexts(connectionString), new FakeTimeProvider(Now)).Make(customer, "test", CancellationToken.None);
        return customer;
    }

    private static async Task Stopped(string connectionString, int feedId, string reason, string? backend, string? id)
    {
        await using var context = Contexts(connectionString).Create();
        await context.Feeds.Where(feed => feed.FeedId == feedId).ExecuteUpdateAsync(set => set
            .SetProperty(feed => feed.StoppedSince, Now)
            .SetProperty(feed => feed.StopReason, reason)
            .SetProperty(feed => feed.StopItemBackend, backend)
            .SetProperty(feed => feed.StopItemId, id));
    }
}
