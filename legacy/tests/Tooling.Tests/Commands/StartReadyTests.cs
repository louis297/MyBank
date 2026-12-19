namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG1 R24: <c>start</c>, Fineract is ready.</summary>
public sealed class StartReadyTests : LegacyBankFixture
{
    [Test]
    public async Task Start_asks_Compose_to_start_fineract_after_the_database_server()
    {
        await RunStart();

        Assert.That(Docker.ComposeCalls.Take(5), Is.EqualTo(new[] { StartDb, ListDatabases, CreateTenants, CreateDefault, StartFineract }));
    }

    [Test]
    public async Task The_health_route_is_asked_with_no_credential()
    {
        await RunStart();

        var health = HealthRequests.First();
        Assert.That(health.Method, Is.EqualTo("GET"));
        Assert.That(health.Header("Authorization"), Is.Null);
    }

    [Test]
    public async Task Waiting_goes_on_after_the_fourth_try_once_6_seconds_have_passed()
    {
        Health = attempt => attempt switch
        {
            1 or 2 => throw new HttpRequestException("Connection refused"),
            3 => CannedHandler.CannedResponse(503, "health-down"),
            _ => CannedHandler.CannedResponse(200, "health-up"),
        };

        await RunStart();

        Assert.That(HealthRequests.Count(), Is.EqualTo(4));
        Assert.That(Time.Elapsed, Is.EqualTo(TimeSpan.FromSeconds(6)));
        Assert.That(Error.ToString(), Does.Not.Contain("did not become ready"));
    }

    [Test]
    public async Task A_200_whose_status_is_not_UP_is_not_ready()
    {
        Health = attempt => attempt == 1
            ? CannedHandler.CannedResponse(200, "health-down")
            : CannedHandler.CannedResponse(200, "health-up");

        await RunStart();

        Assert.That(HealthRequests.Count(), Is.EqualTo(2));
        Assert.That(Time.Elapsed, Is.EqualTo(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public async Task When_Fineract_is_not_ready_in_600_seconds_the_command_fails_and_names_docker_logs()
    {
        Health = _ => CannedHandler.CannedResponse(503, "health-down");

        var exit = await RunStart();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Time.Elapsed, Is.EqualTo(TimeSpan.FromSeconds(600)));
        Assert.That(Error.ToString(), Does.Contain("did not become ready").And.Contain("docker logs mybank-fineract"));
        Assert.That(Network.Sent.Select(sent => sent.Uri.ToString()), Is.All.EqualTo(HealthUri));
    }
}
