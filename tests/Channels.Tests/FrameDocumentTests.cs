using System.Net;
using System.Text.Json;
using MyBank.Channels.Tests.Support;

namespace MyBank.Channels.Tests;

/// <summary>CH8 R22: the frame writes a result that is a document as the route gave it.</summary>
public sealed class FrameDocumentTests
{
    [Test]
    public async Task A_document_is_answered_200_with_its_media_type_its_bytes_and_both_headers()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync("/v1/papers");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.ToString(), Is.EqualTo("application/xml"));
        Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.EqualTo(FrameProgram.Paper));
        Responses.HasContractHeaders(response);
    }

    [Test]
    public async Task A_result_and_an_error_beside_it_are_json_as_before()
    {
        await using var program = await FrameProgram.Start();

        using var result = await program.Client.GetAsync("/v1/things");
        using var error = await program.Client.GetAsync("/v1/refused");

        Assert.That((result.StatusCode, result.Content.Headers.ContentType?.MediaType), Is.EqualTo((HttpStatusCode.OK, "application/json")));
        Assert.That((error.StatusCode, error.Content.Headers.ContentType?.MediaType), Is.EqualTo((HttpStatusCode.NotFound, "application/problem+json")));
    }

    [Test]
    public async Task A_route_that_fails_while_it_makes_its_document_answers_500_and_no_byte_of_one()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Client.GetAsync("/v1/papers/7");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("kind").GetString(), Is.EqualTo("internalError"));
    }

    [Test]
    public async Task With_no_good_credential_the_route_of_a_document_answers_401()
    {
        await using var program = await FrameProgram.Start();

        using var response = await program.Anonymous.GetAsync("/v1/papers");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(program.RoutesCalled, Is.Zero);
    }
}
