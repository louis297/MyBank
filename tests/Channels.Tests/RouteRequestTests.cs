using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MyBank.Channels.Tests.Support;

namespace MyBank.Channels.Tests;

/// <summary>CH3 R11, R13 and R14: what the frame gives a route, how it reads the query, and an error that a route gives back.</summary>
public sealed class RouteRequestTests
{
    private const string Other = "other0123456789abcdefghijklmnopqrstu";

    [Test]
    public async Task A_route_is_given_the_name_of_the_credential_that_the_request_presented()
    {
        await using var program = await FrameProgram.Start(FrameProgram.Credentials(("harbour", FrameProgram.Secret), ("second", Other)));

        foreach (var (secret, name) in new[] { (FrameProgram.Secret, "harbour"), (Other, "second") })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/asked");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
            using var response = await program.Anonymous.SendAsync(request);

            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.That(body.RootElement.GetProperty("credential").GetString(), Is.EqualTo(name));
        }
    }

    [Test]
    public async Task An_error_that_a_route_gives_back_is_written_with_the_status_of_its_kind_and_no_detail()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync("/v1/refused");

        var body = await Responses.IsError(response, HttpStatusCode.NotFound, "unknownAccount");
        Assert.That(body.TryGetProperty("detail", out _), Is.False);
    }

    [Test]
    public async Task An_error_with_a_detail_has_it_in_the_body()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync("/v1/refused-with-detail");

        var body = await Responses.IsError(response, HttpStatusCode.BadRequest, "invalidRequest");
        Assert.That(body.GetProperty("detail").GetString(), Is.EqualTo(FrameProgram.RefusalDetail));
    }

    [TestCase("", "{}")]
    [TestCase("?", "{}")]
    [TestCase("?cursor=abc&limit=5", """{"cursor":"abc","limit":"5"}""")]
    [TestCase("?limit=5", """{"limit":"5"}""")]
    [TestCase("?cursor=abc", """{"cursor":"abc"}""")]
    [TestCase("?cursor=", """{"cursor":""}""")]
    [TestCase("?cursor", """{"cursor":""}""")]
    [TestCase("?cursor=a%2Fb", """{"cursor":"a/b"}""")]
    [TestCase("?c%75rsor=abc", """{"cursor":"abc"}""")]
    public async Task A_route_is_given_the_query_parameters_that_the_request_has(string query, string given)
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync("/v1/asked" + query);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("query").GetRawText(), Is.EqualTo(given));
    }

    [TestCase("?page=2", "page")]
    [TestCase("?limit=5&page=2", "page")]
    [TestCase("?limit=1&limit=2", "limit")]
    [TestCase("?Cursor=x", "Cursor")]
    [TestCase("?cursor=x&Cursor=x", "Cursor")]
    [TestCase("?=x", "")]
    public async Task A_parameter_that_the_route_does_not_name_or_one_twice_answers_400_and_names_it(string query, string named)
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync("/v1/asked" + query);

        var body = await Responses.IsError(response, HttpStatusCode.BadRequest, "invalidRequest");
        Assert.That(body.GetProperty("detail").GetString(), Does.Contain($"'{named}'"));
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task A_parameter_with_a_name_longer_than_a_detail_answers_400_with_a_detail_within_its_length()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync("/v1/asked?" + new string('p', 2000) + "=1");

        var body = await Responses.IsError(response, HttpStatusCode.BadRequest, "invalidRequest");
        Assert.That(body.GetProperty("detail").GetString(), Does.Contain("ppp"));
    }

    [Test]
    public async Task With_no_good_credential_a_wrong_query_answers_401()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Anonymous.GetAsync("/v1/asked?page=2");

        await Responses.IsError(response, HttpStatusCode.Unauthorized, "unauthenticated");
    }
}
