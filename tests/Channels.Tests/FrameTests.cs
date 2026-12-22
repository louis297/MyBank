using System.Net;
using System.Text.Json;
using MyBank.Channels.Tests.Support;
using MyBank.Testing;

namespace MyBank.Channels.Tests;

/// <summary>CH1 R14, R15, R17 and R23: what the frame answers, and what it leaves alone.</summary>
public sealed class FrameTests
{
    [Test]
    public async Task A_route_answers_200_as_json_with_both_headers()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync("/v1/things");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
        Responses.HasContractHeaders(response);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("name").GetString(), Is.EqualTo("thing"));
        Assert.That(body.RootElement.GetProperty("count").GetInt32(), Is.EqualTo(2));
    }

    [Test]
    public async Task A_post_route_answers_200()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.PostAsync("/v1/things", new StringContent("{}", null, "application/json"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Responses.HasContractHeaders(response);
    }

    [Test]
    public async Task A_route_with_a_parameter_gets_its_value()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync("/v1/things/7");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("id").GetString(), Is.EqualTo("7"));
    }

    [Test]
    public async Task The_health_checks_answer_as_before_with_no_version_header()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await FrameProgram.Start(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Core"] = database.Core,
            ["ConnectionStrings:Channels"] = database.Channels,
            ["ConnectionStrings:Payments"] = database.Payments,
            ["Channels:StandInCredentials:local"] = FrameProgram.Secret,
        });

        using var alive = await program.Client.GetAsync("/alive");
        using var health = await program.Client.GetAsync("/health");

        Assert.That(alive.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(health.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(health.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
        Responses.HasNoContractHeader(alive);
        Responses.HasNoContractHeader(health);
    }

    [TestCase("/")]
    [TestCase("/things")]
    [TestCase("/vx/things")]
    public async Task Another_path_answers_404_with_no_body_and_no_version_header(string path)
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.Empty);
        Responses.HasNoContractHeader(response);
    }

    [Test]
    public async Task A_path_in_another_letter_case_is_answered_by_the_frame()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync("/V1/things");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Responses.HasContractHeaders(response);
    }
}
