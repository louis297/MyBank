using System.Text.Json;
using MyBank.Channels.Tests.Support;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH11 R12: what the frame makes of the path and the method of a request, with the made-up routes of
/// <see cref="FrameProgram"/>, of which GET /v1/things/{id} gives back the value that it was given. Each request is sent byte for
/// byte: an HTTP client may write a path and a method anew.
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
        await using var program = await FrameProgram.Start();

        var (status, text) = await RawRequest.Send(program.Client.BaseAddress!, "GET", $"/v1/things/{sent}", Good);

        Assert.That(status, Is.EqualTo(200), text);
        Assert.That(text, Does.Contain(JsonSerializer.Serialize(new { id = value })));
    }
}
