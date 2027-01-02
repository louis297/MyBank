using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CO2 R13: bank-api on the new core, asked at its operator listener for a carry-over of a store whose feeds are in Fineract.</summary>
public sealed class CarryOverTests
{
    private const string Number = "99-0001-0000002-000";

    [Test]
    public async Task Bank_api_asks_the_new_core_what_stands_in_the_way()
    {
        await using var database = await TestRun.FreshDatabase();
        await Feeds.Start(database, Number, "NZD");
        await Feeds.PutIn(database, "fineract");
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), OperatorListenerTests.Variables(database, operatorPort).WithTheNewCore(("NZD", "1010-NZD")));
        Assert.That(await api.WaitUntilAlive(), Is.True, api.Output);
        using var listener = NewCoreHosts.Listener(operatorPort);

        using var response = await listener.GetAsync("/operator/channels/carry-overs/fineract/newcore");
        var body = await response.Content.ReadAsStringAsync();

        // The core has no business date and no account yet, and the feed was never checked.
        Assert.That(body, Does.StartWith("""{"result":"notReady","from":"fineract","to":"newcore","arrivingSideChecked":true,"waitingWork":{"instructions":0,"recalls":0,"clearingBookings":0},"reasons":["backendUnreachable"],"""), api.Output);
        Assert.That(body, Does.Contain("""reasons":["notChecked","unknownAccount"]}"""));
    }
}
