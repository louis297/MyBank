using System.Net;
using MyBank.Channels.Tests.Support;
using static MyBank.Channels.Tests.Support.StoreFixture;
using static MyBank.Channels.Tests.Support.TwoBackends;

namespace MyBank.Channels.Tests;

/// <summary>CO2 R11, R12 and R27: the operator route that carries the feeds over, in the wire shape of the spec, each on a fresh database.</summary>
public sealed class CarryOverRouteTests
{
    private const string Path = "/operator/channels/carry-overs";
    private const string Request = """{"from":"canned","to":"next"}""";

    [Test]
    public async Task The_feeds_are_carried_over_by_the_operator_and_a_repeat_says_so()
    {
        await using var bank = await Start();
        var (account, feedId) = await bank.Feed("NZD", 100m);
        await using var program = await OperatorRouteProgram.Start(bank.Store, bank.Database.Payments, bank.Arriving);

        Assert.That(await Post(program), Is.EqualTo(
            $$$"""{"result":"carriedOver","from":"canned","to":"next","arrivingSideChecked":true,"acceptedBusinessDate":"2026-12-08","backendBusinessDate":"2026-12-08","waitingWork":{"instructions":0,"recalls":0,"clearingBookings":0},"reasons":[],"feeds":["""
            + $$$"""{"feedId":{{{feedId}}},"accountNumber":"{{{account}}}","currency":"NZD","lastSequenceNumber":1,"lastStatementBalance":{"amount":"100.00","currency":"NZD"},"backendBalance":{"amount":"100.00","currency":"NZD"},"positionGiven":"after:1","reasons":[]}]}"""));
        Assert.That(await Post(program), Is.EqualTo(
            $$$"""{"result":"alreadyCarriedOver","from":"canned","to":"next","feeds":[{"feedId":{{{feedId}}},"accountNumber":"{{{account}}}","currency":"NZD","lastSequenceNumber":1,"lastStatementBalance":{"amount":"100.00","currency":"NZD"},"positionGiven":"after:1","reasons":[]}]}"""));
        var record = (await bank.Records()).Single();
        Assert.That((record.CarriedOverBy, record.CarriedOverAt), Is.EqualTo(("ana", Now)), "the operator of the credential");
    }

    [Test]
    public async Task What_is_refused_names_every_reason()
    {
        await using var bank = await Start();
        var (account, _) = await bank.Feed("NZD", 100m);
        bank.Arriving.Account(account).Credit("2", 1m);
        await bank.Payments.LeftWaiting(account);
        await using var program = await OperatorRouteProgram.Start(bank.Store, bank.Database.Payments, bank.Arriving);

        var body = await Post(program);

        Assert.That(body, Does.StartWith("""{"result":"refused","from":"canned","to":"next","arrivingSideChecked":true,""").And.Contain(""","waitingWork":{"instructions":1,"recalls":0,"clearingBookings":0},"reasons":["waitingWork"],""").And.EndWith("""reasons":["balanceDiffers"]}]}"""));
    }

    [Test]
    public async Task Nothing_another_hosts_backend_and_a_third_come_with_the_two_names_alone()
    {
        await using var bank = await Start();
        await using var program = await OperatorRouteProgram.Start(bank.Store, bank.Database.Payments, bank.Arriving);

        Assert.That(await Post(program), Is.EqualTo("""{"result":"nothingToCarryOver","from":"canned","to":"next"}"""));
        Assert.That(await Post(program, """{"from":"next","to":"canned"}"""), Is.EqualTo("""{"result":"notThisBackend","from":"next","to":"canned"}"""));
        var (_, feedId) = await StartedFeed(bank.Store);
        await PutIn(bank.Store, feedId, "other");
        Assert.That(await Post(program), Is.EqualTo("""{"result":"thirdBackend","from":"canned","to":"next"}"""));
    }

    [TestCase("""{"from":"canned"}""")]
    [TestCase("""{"from":"canned","to":7}""")]
    [TestCase("""{"from":"canned","to":"next","force":true}""")]
    [TestCase("""{"from":"Canned","to":"next"}""")]
    [TestCase("""{"from":"canned","to":"new-core"}""")]
    [TestCase("""{"from":"next","to":"next"}""")]
    public async Task A_body_outside_its_form_is_an_invalid_request_and_nothing_is_read(string json)
    {
        await using var bank = await Start();
        var (account, _) = await bank.Feed("NZD", 100m);
        await using var program = await OperatorRouteProgram.Start(bank.Store, bank.Database.Payments, bank.Arriving);

        var (status, _, body) = await program.Post(Path, json);

        Assert.That(status, Is.EqualTo(HttpStatusCode.BadRequest), body);
        Assert.That(body, Does.Contain("invalidRequest"));
        Assert.That(bank.Arriving.Account(account).Calls, Is.Zero);
        Assert.That(await bank.Records(), Is.Empty);
    }

    private static async Task<string> Post(OperatorRouteProgram program, string json = Request)
    {
        var (status, _, body) = await program.Post(Path, json);
        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
        return body;
    }
}
