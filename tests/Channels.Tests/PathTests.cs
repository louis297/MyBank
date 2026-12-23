using System.Text.Json;
using MyBank.Channels.Frame;
using MyBank.Channels.Tests.Support;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH11 R12 to R14: what the frame makes of the path and the method of a request, with two routes: GET /v1/things/{id}, which
/// gives back the value that it was given, and POST /v1/things. Each request is sent byte for byte: an HTTP client may write a path
/// and a method anew.
/// </summary>
public class PathTests
{
    private const string Good = $"Authorization: Bearer {FrameProgram.Secret}";

    // ---- R12: a path parameter is decoded once ----

    [TestCase("%41", "A")]
    [TestCase("%2541", "%41")]
    [TestCase("a%2Fb", "a%2Fb")]
    [TestCase("a%252Fb", "a%2Fb")]
    [TestCase("a%20b", "a b")]
    [TestCase("%C4%81", "ā")]
    public async Task The_value_of_a_parameter_is_decoded_once(string sent, string value)
    {
        await using var program = await Program();

        var (status, text) = await RawRequest.Send(program.Client.BaseAddress!, "GET", $"/v1/things/{sent}", Good);

        Assert.That(status, Is.EqualTo(200), text);
        Assert.That(text, Does.Contain(JsonSerializer.Serialize(new { id = value })));
    }

    // ---- R13: a path is matched whole ----

    [TestCase("//v1/things/a")]
    [TestCase("/v1//things/a")]
    [TestCase("/v1/things//a")]
    [TestCase("/v1/things/a/")]
    [TestCase("/v1/things/")]
    public async Task A_path_with_an_empty_segment_is_no_route(string path)
    {
        await using var program = await Program();

        var (status, text) = await RawRequest.Send(program.Client.BaseAddress!, "GET", path, Good);

        Assert.That(status, Is.EqualTo(404), text);
        Assert.That(text, Does.Contain("\"kind\":\"unknownRoute\""));
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [TestCase("//v1/things/a")]
    [TestCase("/v1/things/a/")]
    [TestCase("/v1/things/a")]
    public async Task With_no_good_credential_a_path_with_an_empty_segment_answers_401_as_any_other(string path)
    {
        await using var program = await Program();

        var (status, text) = await RawRequest.Send(program.Client.BaseAddress!, "GET", path);

        Assert.That(status, Is.EqualTo(401), text);
    }

    [Test]
    public async Task A_literal_segment_matches_in_another_letter_case()
    {
        await using var program = await Program();

        var (status, text) = await RawRequest.Send(program.Client.BaseAddress!, "GET", "/V1/Things/a", Good);

        Assert.That(status, Is.EqualTo(200), text);
        Assert.That(text, Does.Contain("{\"id\":\"a\"}"));
    }

    // ---- R14: a method is compared exactly ----

    [TestCase("get")]
    [TestCase("Get")]
    [TestCase("gET")]
    [TestCase("PUT")]
    public async Task A_method_that_is_not_the_routes_in_its_letters_answers_405_with_the_one_it_has(string method)
    {
        await using var program = await Program();

        var (status, text) = await RawRequest.Send(program.Client.BaseAddress!, method, "/v1/things/a", Good);

        Assert.That(status, Is.EqualTo(405), text);
        Assert.That(text, Does.Contain("\r\nAllow: GET\r\n").And.Contain("\"kind\":\"unknownRoute\""));
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task A_post_in_small_letters_answers_405_and_its_body_is_not_read()
    {
        await using var program = await Program();

        var (status, text) = await RawRequest.SendWithBody(
            program.Client.BaseAddress!, "post", "/v1/things", "{\"a\":1}", Good, "Content-Type: application/json", "Content-Length: 7");

        Assert.That(status, Is.EqualTo(405), text);
        Assert.That(text, Does.Contain("\r\nAllow: POST\r\n").And.Contain("\"kind\":\"unknownRoute\""));
        Assert.That((program.RoutesCalled, program.BodyBytesRead), Is.EqualTo((0, 0L)));
    }

    private static Task<FrameProgram> Program() => FrameProgram.Start(
        calls =>
        [
            new ContractRoute("GET", "/v1/things/{id}", [], (request, _) => calls.Result(new { id = request.Values["id"] })),
            new ContractRoute("POST", "/v1/things", [], (_, _) => calls.Result(new { added = true })),
        ],
        new CredentialsOfTest(("local", FrameProgram.Secret)));
}
