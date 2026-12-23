using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Frame;
using MyBank.Channels.Tests.Support;

namespace MyBank.Channels.Tests;

/// <summary>CH4 R9 and R10: the frame reads the body of a POST, and holds it against the fields that the route names.</summary>
public sealed class BodyReadingTests
{
    private const string Good = """{ "name": "a", "owner": { "id": "x" } }""";
    private const int MostBytes = 65_536;

    [TestCase(Good, """{"name":"a","owner.id":"x"}""")]
    [TestCase("""{ "name": "a", "note": "b c", "owner": { "id": "x" } }""", """{"name":"a","note":"b c","owner.id":"x"}""")]
    [TestCase("{\r\n\t\"owner\" : {\"id\":\"x\"},\r\n\t\"name\" : \"a\"\r\n}\r\n", """{"name":"a","owner.id":"x"}""")]
    [TestCase("""{ "name": "", "owner": { "id": " \u0101 " } }""", """{"name":"","owner.id":" ā "}""")]
    public async Task A_route_is_given_the_strings_of_the_body_as_they_were_sent(string body, string given)
    {
        await using var program = await Program();

        Assert.That(await Given(program, Json(body)), Is.EqualTo(given));
    }

    [TestCase("application/json; charset=utf-8")]
    [TestCase("application/json;charset=\"UTF-8\"")]
    [TestCase("Application/JSON")]
    public async Task The_media_type_may_say_that_the_text_is_utf_8(string contentType)
    {
        await using var program = await Program();

        Assert.That(await Given(program, Content(Encoding.UTF8.GetBytes(Good), contentType)), Is.EqualTo("""{"name":"a","owner.id":"x"}"""));
    }

    [TestCase(null)]
    [TestCase("text/plain")]
    [TestCase("application/problem+json")]
    [TestCase("application/json; charset=iso-8859-1")]
    public async Task Another_media_type_and_none_answers_415(string? contentType)
    {
        await using var program = await Program();

        using var response = await program.Client.PostAsync("/v1/things", Content(Encoding.UTF8.GetBytes(Good), contentType));

        var body = await Responses.IsError(response, HttpStatusCode.UnsupportedMediaType, "invalidRequest");
        Assert.That(body.TryGetProperty("detail", out _), Is.False);
        Assert.That((program.RoutesCalled, program.BodyBytesRead), Is.EqualTo((0, 0L)));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task A_body_of_one_byte_too_many_answers_413_and_one_of_the_greatest_length_reaches_the_route(bool saysItsLength)
    {
        await using var program = await Program();

        using (var response = await Post(program, OfLength(MostBytes + 1), saysItsLength))
        {
            var body = await Responses.IsError(response, HttpStatusCode.RequestEntityTooLarge, "invalidRequest");
            Assert.That(body.TryGetProperty("detail", out _), Is.False);
        }

        Assert.That(program.RoutesCalled, Is.Zero);
        Assert.That(program.BodyBytesRead, saysItsLength ? Is.Zero : Is.EqualTo(MostBytes + 1));

        using (var response = await Post(program, OfLength(MostBytes), saysItsLength))
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        Assert.That(program.RoutesCalled, Is.EqualTo(1));
    }

    [TestCase("", null)]
    [TestCase("[]", null)]
    [TestCase("\"a\"", null)]
    [TestCase("""{ "name": "a", "owner": { "id": """, null)]
    [TestCase(Good + " more", null)]
    [TestCase(Good + Good, null)]
    [TestCase("""{ "name": "a", "nmae": "b", "owner": { "id": "x" } }""", "nmae")]
    [TestCase("""{ "Name": "a", "owner": { "id": "x" } }""", "Name")]
    [TestCase("""{ "name": "a", "name": "a", "owner": { "id": "x" } }""", "name")]
    [TestCase("""{ "name": "a", "owner": { "id": "x", "id": "x" } }""", "owner.id")]
    [TestCase("""{ "name": "a" }""", "owner")]
    [TestCase("""{ "owner": { "id": "x" } }""", "name")]
    [TestCase("""{ "name": "a", "owner": { } }""", "owner.id")]
    [TestCase("""{ "name": "a", "owner": { "id": "x", "more": 1 } }""", "owner.more")]
    [TestCase("""{ "name": null, "owner": { "id": "x" } }""", "name")]
    [TestCase("""{ "name": "a", "note": null, "owner": { "id": "x" } }""", "note")]
    [TestCase("""{ "name": 7, "owner": { "id": "x" } }""", "name")]
    [TestCase("""{ "name": "a", "owner": "x" }""", "owner")]
    [TestCase("""{ "name": "\ud800", "owner": { "id": "x" } }""", "name")]
    [TestCase("""{ "name": "a", "owner": { "id": "x", "\ud800": "b" } }""", "owner")]
    public async Task A_body_that_is_not_as_the_route_names_it_answers_400_and_names_the_field(string body, string? named)
    {
        await using var program = await Program();

        await AssertRefused(program, Json(body), named);
    }

    [Test]
    public async Task A_body_that_is_not_utf_8_answers_400()
    {
        await using var program = await Program();

        await AssertRefused(program, Content(Encoding.Latin1.GetBytes("""{ "name": "Whānau é", "owner": { "id": "x" } }"""), "application/json"), named: null);
        await AssertRefused(program, Content(Encoding.Unicode.GetBytes(Good), "application/json"), named: null);
    }

    [Test]
    public async Task A_body_in_chunks_that_are_not_well_formed_answers_400_and_is_no_fault()
    {
        await using var program = await Program();

        var (status, text) = await RawRequest.SendWithBody(
            new Uri(program.Client.BaseAddress!, "/"), "POST", "/v1/things", "zz\r\n",
            $"Authorization: Bearer {FrameProgram.Secret}", "Content-Type: application/json", "Transfer-Encoding: chunked");

        Assert.That(status, Is.EqualTo(400), text);
        Assert.That(text, Does.Contain("\"kind\":\"invalidRequest\"").And.Contain("\"detail\""));
        Assert.That(program.RoutesCalled, Is.Zero);
        Assert.That(program.Logs.Entries.Where(entry => entry.Level >= LogLevel.Error), Is.Empty);
    }

    [Test]
    public async Task A_field_with_a_name_longer_than_a_detail_answers_400_with_a_detail_within_its_length()
    {
        await using var program = await Program();

        await AssertRefused(program, Json($$"""{ "{{new string('p', 2000)}}": "a" }"""), named: null);
    }

    [Test]
    public async Task With_no_good_credential_a_large_body_answers_401_and_nothing_of_it_is_read()
    {
        await using var program = await Program();

        using var response = await program.Anonymous.PostAsync("/v1/things", Content(new byte[10_000_000], "application/json"));

        await Responses.IsError(response, HttpStatusCode.Unauthorized, "unauthenticated");
        Assert.That(program.BodyBytesRead, Is.Zero);
    }

    [Test]
    public async Task A_method_that_the_path_does_not_have_answers_405_and_allows_POST()
    {
        await using var program = await Program();

        using var response = await program.Client.GetAsync("/v1/things");

        await Responses.IsError(response, HttpStatusCode.MethodNotAllowed, "unknownRoute");
        Assert.That(response.Content.Headers.Allow, Is.EqualTo(new[] { "POST" }));
    }

    [Test]
    public async Task A_GET_route_is_given_no_body()
    {
        await using var program = await Program();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/asked") { Content = Json(Good) };
        using var response = await program.Client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo("{}"));
        Assert.That(program.BodyBytesRead, Is.Zero);
    }

    /// <summary>The made-up route of the test list, which answers what it was given, and a GET that does.</summary>
    private static Task<FrameProgram> Program() => FrameProgram.Start(
        calls =>
        [
            new("POST", "/v1/things", [], (request, _) => calls.Result(request.Body))
            {
                Body = [BodyField.Text("name"), BodyField.OptionalText("note"), BodyField.Object("owner", BodyField.Text("id"))],
            },
            new("GET", "/v1/asked", [], (request, _) => calls.Result(request.Body)),
        ],
        new CredentialsOfTest(("local", FrameProgram.Secret)));

    private static HttpContent Json(string body) => Content(Encoding.UTF8.GetBytes(body), "application/json");

    private static ByteArrayContent Content(byte[] body, string? contentType)
    {
        var content = new ByteArrayContent(body);
        if (contentType is not null)
        {
            content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        }

        return content;
    }

    /// <summary>A good object of so many bytes.</summary>
    private static byte[] OfLength(int bytes) => Encoding.UTF8.GetBytes(Good + new string(' ', bytes - Good.Length));

    private static Task<HttpResponseMessage> Post(FrameProgram program, byte[] body, bool saysItsLength)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/things") { Content = Content(body, "application/json") };
        request.Headers.TransferEncodingChunked = !saysItsLength;
        return program.Client.SendAsync(request);
    }

    /// <summary>What the route says it was given, with the fields in the order of their paths.</summary>
    private static async Task<string> Given(FrameProgram program, HttpContent content)
    {
        using var response = await program.Client.PostAsync("/v1/things", content);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        var given = JsonSerializer.Deserialize<Dictionary<string, string>>(await response.Content.ReadAsStringAsync())!;
        return "{" + string.Join(",", given.OrderBy(field => field.Key, StringComparer.Ordinal).Select(field => $"\"{field.Key}\":\"{field.Value}\"")) + "}";
    }

    private static async Task AssertRefused(FrameProgram program, HttpContent content, string? named)
    {
        using var response = await program.Client.PostAsync("/v1/things", content);

        var body = await Responses.IsError(response, HttpStatusCode.BadRequest, "invalidRequest");
        Assert.That(body.TryGetProperty("detail", out var detail), Is.True, "a detail");
        Assert.That(detail.GetString(), named is null ? Is.Not.Empty : Does.Contain($"'{named}'"));
        Assert.That(program.RoutesCalled, Is.Zero);
    }
}
