using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using MyBank.ServiceDefaults.Tests.Support;
using MyBank.Testing;

namespace MyBank.ServiceDefaults.Tests;

/// <summary>SK3 R7 and R8: the two health checks, and the database checks behind /health.</summary>
public sealed class HealthCheckTests
{
    private static readonly string[] CheckNames = ["database:core", "database:channels", "database:payments"];

    [Test]
    public async Task Health_answers_200_with_three_healthy_checks_in_order_as_json_and_not_to_be_stored()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await SmallProgram.Start("test-host", Strings(database));

        using var response = await program.Client.GetAsync("/health");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
        Assert.That(response.Headers.GetValues("Cache-Control"), Is.EqualTo(new[] { "no-store" }));
        var body = await Body(response);
        Assert.That(body.Status, Is.EqualTo("healthy"));
        Assert.That(body.Checks, Is.EqualTo(CheckNames.Select(name => (name, "healthy"))));
    }

    [Test]
    public async Task Alive_answers_200_healthy_with_no_check()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await SmallProgram.Start("test-host", Strings(database));

        using var response = await program.Client.GetAsync("/alive");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
        Assert.That(response.Headers.GetValues("Cache-Control"), Is.EqualTo(new[] { "no-store" }));
        var body = await Body(response);
        Assert.That(body.Status, Is.EqualTo("healthy"));
        Assert.That(body.Checks, Is.Empty);
    }

    [Test]
    public async Task With_a_wrong_password_for_payments_health_answers_503_and_only_that_check_is_unhealthy()
    {
        var database = await TestRun.SharedDatabase();
        const string wrongPassword = "WrongPassword123";
        var payments = new SqlConnectionStringBuilder(database.Payments) { Password = wrongPassword }.ConnectionString;
        await using var program = await SmallProgram.Start(
            "test-host", SmallProgram.ModuleConnectionStrings(database.Core, database.Channels, payments));

        using var response = await program.Client.GetAsync("/health");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        var text = await response.Content.ReadAsStringAsync();
        var body = Parse(text);
        Assert.That(body.Status, Is.EqualTo("unhealthy"));
        Assert.That(body.Checks, Is.EqualTo(new[]
        {
            ("database:core", "healthy"),
            ("database:channels", "healthy"),
            ("database:payments", "unhealthy"),
        }));
        AssertHoldsNothingElse(text);
        Assert.That(text, Does.Not.Contain("mybank_").And.Not.Contain(wrongPassword).And.Not.Contain("18456"));
        Assert.That(
            program.Logs.Entries.Where(entry => entry.Level == LogLevel.Warning).Select(entry => entry.Message),
            Has.Some.Contain("database:payments").And.Contain("18456"));
    }

    [Test]
    public async Task With_a_server_that_does_not_answer_health_answers_503_with_three_unhealthy_checks_and_alive_still_200()
    {
        var port = FreeLoopbackPort();
        await using var program = await SmallProgram.Start(
            "test-host", SmallProgram.ModuleConnectionStrings(At(port, "mybank_core"), At(port, "mybank_channels"), At(port, "mybank_payments")));

        using var health = await program.Client.GetAsync("/health");
        using var alive = await program.Client.GetAsync("/alive");

        Assert.That(health.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        var body = await Body(health);
        Assert.That(body.Status, Is.EqualTo("unhealthy"));
        Assert.That(body.Checks, Is.EqualTo(CheckNames.Select(name => (name, "unhealthy"))));
        Assert.That(alive.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    private static Dictionary<string, string?> Strings(TestDatabase database) =>
        SmallProgram.ModuleConnectionStrings(database.Core, database.Channels, database.Payments);

    [Test]
    public async Task With_one_check_degraded_and_none_unhealthy_health_answers_200_and_the_whole_is_degraded()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await SmallProgram.Start("test-host", Strings(database), WithCheck("test:degraded", HealthCheckResult.Degraded()));

        using var response = await program.Client.GetAsync("/health");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = await Body(response);
        Assert.That(body.Status, Is.EqualTo("degraded"));
        Assert.That(body.Checks, Is.EqualTo(CheckNames.Select(name => (name, "healthy")).Append(("test:degraded", "degraded"))));
    }

    [Test]
    public async Task With_one_check_degraded_and_one_unhealthy_health_answers_503_and_the_whole_is_unhealthy()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await SmallProgram.Start(
            "test-host",
            Strings(database),
            builder =>
            {
                WithCheck("test:degraded", HealthCheckResult.Degraded())(builder);
                WithCheck("test:unhealthy", HealthCheckResult.Unhealthy())(builder);
            });

        using var response = await program.Client.GetAsync("/health");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        var body = await Body(response);
        Assert.That(body.Status, Is.EqualTo("unhealthy"));
        Assert.That(body.Checks.TakeLast(2), Is.EqualTo(new[] { ("test:degraded", "degraded"), ("test:unhealthy", "unhealthy") }));
    }

    [Test]
    public async Task A_field_of_its_own_that_a_check_gives_is_in_its_object_after_the_status_and_in_no_other()
    {
        var database = await TestRun.SharedDatabase();
        var field = new Dictionary<string, object> { ["businessDate"] = "2026-12-06" };
        await using var program = await SmallProgram.Start(
            "test-host",
            Strings(database),
            builder =>
            {
                WithCheck("test:field", HealthCheckResult.Healthy(data: field))(builder);
                WithCheck("test:degraded", HealthCheckResult.Degraded(data: field))(builder);
                WithCheck("test:none", HealthCheckResult.Healthy())(builder);
            });

        using var response = await program.Client.GetAsync("/health");

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("checks").EnumerateArray().TakeLast(4).Select(check => check.GetRawText()), Is.EqualTo(new[]
        {
            "{\"name\":\"database:payments\",\"status\":\"healthy\"}",
            "{\"name\":\"test:field\",\"status\":\"healthy\",\"businessDate\":\"2026-12-06\"}",
            "{\"name\":\"test:degraded\",\"status\":\"degraded\",\"businessDate\":\"2026-12-06\"}",
            "{\"name\":\"test:none\",\"status\":\"healthy\"}",
        }));
    }

    private static Action<Microsoft.AspNetCore.Builder.WebApplicationBuilder> WithCheck(string name, HealthCheckResult result) =>
        builder => builder.Services.AddHealthChecks().AddCheck(name, () => result);

    private static async Task<(string Status, IReadOnlyList<(string Name, string Status)> Checks)> Body(HttpResponseMessage response) =>
        Parse(await response.Content.ReadAsStringAsync());

    private static (string Status, IReadOnlyList<(string Name, string Status)> Checks) Parse(string text)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        var checks = root.GetProperty("checks").EnumerateArray()
            .Select(check => (check.GetProperty("name").GetString()!, check.GetProperty("status").GetString()!))
            .ToList();
        return (root.GetProperty("status").GetString()!, checks);
    }

    /// <summary>The body has the fields of the wire shape and no other.</summary>
    private static void AssertHoldsNothingElse(string text)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        Assert.That(root.EnumerateObject().Select(property => property.Name), Is.EquivalentTo(new[] { "status", "checks" }));
        foreach (var check in root.GetProperty("checks").EnumerateArray())
        {
            Assert.That(check.EnumerateObject().Select(property => property.Name), Is.EquivalentTo(new[] { "name", "status" }));
        }
    }

    private static string At(int port, string login) => new SqlConnectionStringBuilder
    {
        DataSource = $"tcp:127.0.0.1,{port}",
        InitialCatalog = "MyBank",
        UserID = login,
        Password = "NotARealPassword1",
        TrustServerCertificate = true,
    }.ConnectionString;

    private static int FreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
