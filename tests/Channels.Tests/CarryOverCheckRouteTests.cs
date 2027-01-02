using System.Net;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using static MyBank.Channels.Tests.Support.StoreFixture;
using static MyBank.Channels.Tests.Support.TwoBackends;

namespace MyBank.Channels.Tests;

/// <summary>CO2 R13 and R27: the operator route that checks a carry-over, in the wire shape of the spec, each on a fresh database.</summary>
public sealed class CarryOverCheckRouteTests
{
    private const string Path = $"/operator/channels/carry-overs/{Left}/{Next}";

    [Test]
    public async Task Ready_gives_both_sides_and_each_feed_with_its_position()
    {
        await using var bank = await Start();
        var (nzd, first) = await bank.Feed("NZD", 100m, -30m);
        var (usd, second) = await bank.Feed("USD");
        await using var program = await OperatorRouteProgram.Start(bank.Store, bank.Database.Payments, bank.Arriving);

        Assert.That(await Get(program), Is.EqualTo(
            $$$"""{"result":"ready","from":"canned","to":"next","arrivingSideChecked":true,"acceptedBusinessDate":"2026-12-08","backendBusinessDate":"2026-12-08","waitingWork":{"instructions":0,"recalls":0,"clearingBookings":0},"reasons":[],"feeds":["""
            + $$$"""{"feedId":{{{first}}},"accountNumber":"{{{nzd}}}","currency":"NZD","lastSequenceNumber":2,"lastStatementBalance":{"amount":"70.00","currency":"NZD"},"backendBalance":{"amount":"70.00","currency":"NZD"},"positionGiven":"after:1","reasons":[]},"""
            + $$$"""{"feedId":{{{second}}},"accountNumber":"{{{usd}}}","currency":"USD","lastSequenceNumber":0,"lastStatementBalance":{"amount":"0.00","currency":"USD"},"backendBalance":{"amount":"0.00","currency":"USD"},"reasons":[]}]}"""));
    }

    [Test]
    public async Task A_host_on_the_backend_that_is_left_says_that_it_looked_at_one_side()
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m);
        await using var program = await OperatorRouteProgram.Start(bank.Store, bank.Database.Payments, bank.Leaving);

        Assert.That(await Get(program), Is.EqualTo(
            $$$"""{"result":"ready","from":"canned","to":"next","arrivingSideChecked":false,"acceptedBusinessDate":"2026-12-08","waitingWork":{"instructions":0,"recalls":0,"clearingBookings":0},"reasons":[],"feeds":["""
            + $$$"""{"feedId":{{{feedId}}},"accountNumber":"{{{account}}}","currency":"NZD","lastSequenceNumber":1,"lastStatementBalance":{"amount":"100.00","currency":"NZD"},"reasons":[]}]}"""));
    }

    [Test]
    public async Task Not_ready_gives_the_words_of_every_reason()
    {
        await using var bank = await Start();
        var (account, _) = await bank.Feed("NZD", 100m);
        var (_, second) = await bank.Feed("NZD", 100m);
        await IntakeRunTests.Run(bank.Store, bank.Leaving, second, businessDate: null);
        bank.Arriving.Account(account).Credit("2", 1m);
        bank.Arriving.BusinessDate = A.AddDays(-1);
        await bank.Payments.Set(await bank.Payments.Inward(account), "settling");
        await bank.Hold(A.AddDays(30));
        await using var program = await OperatorRouteProgram.Start(bank.Store, bank.Database.Payments, bank.Arriving);

        var body = await Get(program);

        Assert.That(body, Does.StartWith("""{"result":"notReady","from":"canned","to":"next","arrivingSideChecked":true,"acceptedBusinessDate":"2026-12-08","backendBusinessDate":"2026-12-07","waitingWork":{"instructions":0,"recalls":0,"clearingBookings":1},"reasons":["held","waitingWork","businessDateDiffers"],"feeds":["""));
        Assert.That(body, Does.Contain("""backendBalance":{"amount":"101.00","currency":"NZD"},"reasons":["balanceDiffers"]}""").And.Contains("""positionGiven":"after:1","reasons":["checkedOnAnotherDate"]}"""));
    }

    [TestCase("unknown", "unknownAccount")]
    [TestCase("away", "backendUnreachable")]
    [TestCase("currency", "currencyDiffers")]
    [TestCase("stopped", "stopped")]
    [TestCase("unchecked", "notChecked")]
    public async Task Each_reason_of_a_feed_has_its_word(string what, string word)
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m);
        var next = bank.Arriving.Account(account);
        next.Unknown = what == "unknown";
        next.Unreachable = what == "away" ? "away" : null;
        next.Balance = what == "currency" ? Money.Of(100m, Currency.FromCode("USD")) : null;
        if (what is "stopped" or "unchecked")
        {
            bank.Leaving.Account(account).Balance = Money.Of(1m, Currency.FromCode("NZD"));
            await IntakeRunTests.Run(bank.Store, bank.Leaving, feedId, businessDate: A);
            await using var context = Contexts(bank.Store).Create();
            if (what == "unchecked")
            {
                var feed = await context.Feeds.FindAsync(feedId);
                (feed!.StoppedSince, feed.StopReason) = (null, null);
                await context.SaveChangesAsync();
            }
        }

        await using var program = await OperatorRouteProgram.Start(bank.Store, bank.Database.Payments, bank.Arriving);

        Assert.That(await Get(program), Does.EndWith($$"""reasons":["{{word}}"]}]}"""));
    }

    [Test]
    public async Task Nothing_to_carry_over_and_a_third_backend_come_with_the_two_names_alone()
    {
        await using var bank = await Start();
        await using var program = await OperatorRouteProgram.Start(bank.Store, bank.Database.Payments, bank.Arriving);
        Assert.That(await Get(program), Is.EqualTo("""{"result":"nothingToCarryOver","from":"canned","to":"next"}"""));

        var (_, feedId) = await StartedFeed(bank.Store);
        await PutIn(bank.Store, feedId, "other");
        Assert.That(await Get(program), Is.EqualTo("""{"result":"thirdBackend","from":"canned","to":"next"}"""));
    }

    [Test]
    public async Task Already_carried_over_comes_with_each_feed_as_its_record_has_it()
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m);
        await PutIn(bank.Store, feedId, Next);
        await using (var context = Contexts(bank.Store).Create())
        {
            context.FeedCarryOvers.Add(new FeedCarryOverRecord
            {
                FeedId = feedId, FromBackend = Left, ToBackend = Next, AtSequenceNumber = 1, Currency = Currency.FromCode("NZD"), StatementBalance = Money.Of(100m, Currency.FromCode("NZD")),
                PositionLeft = "after:1", PositionGiven = "after:1", BusinessDate = A, CarriedOverAt = Now, CarriedOverBy = "ana",
            });
            await context.SaveChangesAsync();
        }

        await using var program = await OperatorRouteProgram.Start(bank.Store, bank.Database.Payments, bank.Arriving);

        Assert.That(await Get(program), Is.EqualTo(
            $$$"""{"result":"alreadyCarriedOver","from":"canned","to":"next","feeds":[{"feedId":{{{feedId}}},"accountNumber":"{{{account}}}","currency":"NZD","lastSequenceNumber":1,"lastStatementBalance":{"amount":"100.00","currency":"NZD"},"positionGiven":"after:1","reasons":[]}]}"""));
    }

    [TestCase("Fineract", "next")]
    [TestCase("canned", "new-core")]
    [TestCase("canned", "canned")]
    public async Task A_value_that_is_no_backends_name_and_the_same_name_twice_are_an_invalid_request(string from, string to)
    {
        await using var bank = await Start();
        await using var program = await OperatorRouteProgram.Start(bank.Store, bank.Database.Payments, bank.Arriving);

        var (status, _, body) = await program.Get($"/operator/channels/carry-overs/{from}/{to}");

        Assert.That(status, Is.EqualTo(HttpStatusCode.BadRequest), body);
        Assert.That(body, Does.Contain("invalidRequest"));
    }

    private static async Task<string> Get(OperatorRouteProgram program)
    {
        var (status, _, body) = await program.Get(Path);
        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
        return body;
    }
}
