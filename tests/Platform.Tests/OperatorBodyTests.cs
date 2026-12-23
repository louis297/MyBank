using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Tests.Support;
using MyBank.Platform.Tests.Support;
using static MyBank.Platform.Tests.Support.OperatorResponses;

namespace MyBank.Platform.Tests;

/// <summary>CH2 R58: how the frame reads a request, before the route is called.</summary>
public class OperatorBodyTests
{
    [TestCase("{\"name\": \"a\"}")]
    [TestCase("{\"name\": \"a\", \"count\": 2}")]
    [TestCase("  {\n  \"count\" : 2 ,\n \"name\":\"a\"\n}  ")]
    public async Task A_body_in_its_form_is_taken(string json)
    {
        await using var program = await OperatorProgram.Start();

        using var response = await program.Client.PostAsync("/operator/test/things", Json(json));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(program.RoutesCalled, Is.EqualTo(1));
    }

    private static IEnumerable<TestCaseData> Refused()
    {
        yield return Case("text/plain", "{\"name\": \"a\"}", null).SetName("Another media type");
        yield return Case("application/json", string.Empty, null).SetName("No body");
        yield return Case("application/json", "[]", null).SetName("An array");
        yield return Case("application/json", "\"a\"", null).SetName("A string");
        yield return Case("application/json", "{\"name\": \"a\"", null).SetName("JSON that breaks off");
        yield return Case("application/json", "{\"name\": \"" + new string('a', 65_537 - 12) + "\"}", null).SetName("A body of 65,537 bytes");
        yield return Case("application/json", "{\"name\": \"a\", \"nmae\": \"b\"}", "nmae").SetName("A field the route did not name");
        yield return Case("application/json", "{\"name\": \"a\", \"name\": \"b\"}", "name").SetName("A field that is there twice");
        yield return Case("application/json", "{\"count\": 2}", "name").SetName("A field that must be there and is not");
        yield return Case("application/json", "{\"name\": null}", "name").SetName("A null");
        yield return Case("application/json", "{\"name\": 7}", "name").SetName("A number for a string");
        yield return Case("application/json", "{\"name\": \"a\", \"count\": \"2\"}", "count").SetName("A string for a whole number");
        yield return Case("application/json", "{\"name\": \"a\", \"count\": 2.5}", "count").SetName("A fraction for a whole number");
        yield return Case("application/json", "{\"name\": \"\\ud800\"}", "name").SetName("A string that is not text");
        yield return Case("application/json", "{\"name\": \"a\", \"\\ud800\": \"b\"}", null).SetName("A field whose name is not text");
        yield return Case("application/json", "{\"name\": {\"a\": 1, \"a\": 2}, \"\\ud800\": \"b\"}", null).SetName("A field that is there twice, inside another, beside a name that is not text");
    }

    private static TestCaseData Case(string mediaType, string body, string? named) => new(mediaType, body, named);

    [TestCaseSource(nameof(Refused))]
    public async Task A_body_outside_its_form_answers_400_invalid_request_and_the_route_is_not_called(string mediaType, string body, string? named)
    {
        await using var program = await OperatorProgram.Start();

        using var response = await program.Client.PostAsync("/operator/test/things", new StringContent(body, Encoding.UTF8, mediaType));

        var error = await IsError(response, HttpStatusCode.BadRequest, "invalidRequest", withDetail: true);
        Assert.That(program.RoutesCalled, Is.Zero);
        if (named is not null)
        {
            Assert.That(error.GetProperty("detail").GetString(), Does.Contain($"'{named}'"));
        }
    }

    [Test]
    public async Task A_body_that_is_not_utf_8_answers_400_and_the_route_is_not_called()
    {
        await using var program = await OperatorProgram.Start();
        using var content = new ByteArrayContent(Encoding.Latin1.GetBytes("{\"name\": \"Whānau é\"}"));
        content.Headers.ContentType = new("application/json");

        using var response = await program.Client.PostAsync("/operator/test/things", content);

        await IsError(response, HttpStatusCode.BadRequest, "invalidRequest", withDetail: true);
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task A_body_in_chunks_that_are_not_well_formed_answers_400_and_is_no_fault()
    {
        await using var program = await OperatorProgram.Start();

        var (status, text) = await RawRequest.SendWithBody(
            program.OperatorAddress, "POST", "/operator/test/things", "zz\r\n",
            $"Authorization: Bearer {OperatorProgram.Secret}", "Content-Type: application/json", "Transfer-Encoding: chunked");

        Assert.That(status, Is.EqualTo(400), text);
        Assert.That(text, Does.Contain("\"kind\":\"invalidRequest\"").And.Contain("\"detail\""));
        Assert.That(program.RoutesCalled, Is.Zero);
        Assert.That(program.Logs.Entries.Where(entry => entry.Level >= LogLevel.Error), Is.Empty);
    }

    [Test]
    public async Task A_body_of_exactly_65536_bytes_is_read()
    {
        await using var program = await OperatorProgram.Start();
        var json = "{\"name\": \"" + new string('a', 65_536 - 12) + "\"}";
        Assert.That(Encoding.UTF8.GetByteCount(json), Is.EqualTo(65_536));

        using var response = await program.Client.PostAsync("/operator/test/things", Json(json));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("POST", "/operator/test/things?force=true")]
    [TestCase("GET", "/operator/test/things?x=1")]
    public async Task A_query_parameter_the_route_did_not_name_answers_400(string method, string path)
    {
        await using var program = await OperatorProgram.Start();
        using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = method == "POST" ? Json("{\"name\": \"a\"}") : null };

        using var response = await program.Client.SendAsync(request);

        await IsError(response, HttpStatusCode.BadRequest, "invalidRequest", withDetail: true);
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task The_body_of_a_GET_is_not_read()
    {
        await using var program = await OperatorProgram.Start();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/operator/test/things") { Content = new StringContent("not json at all", Encoding.UTF8, "text/plain") };

        using var response = await program.Client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(program.BodyBytesRead, Is.Zero);
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");
}
