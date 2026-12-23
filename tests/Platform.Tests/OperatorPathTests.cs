using System.Text.Json;
using MyBank.Channels.Tests.Support;
using MyBank.Platform.Tests.Support;

namespace MyBank.Platform.Tests;

/// <summary>
/// CH11 R12: what the operator frame makes of the path and the method of a request, with the made-up routes of
/// <see cref="OperatorProgram"/>, of which GET /operator/test/things/{thing} gives back the value that it was given. Each request is
/// sent byte for byte: an HTTP client may write a path and a method anew.
/// </summary>
public class OperatorPathTests
{
    private const string Good = $"Authorization: Bearer {OperatorProgram.Secret}";

    // ---- R12: a path parameter is decoded once ----

    [TestCase("%41", "A")]
    [TestCase("%2541", "%41")]
    [TestCase("a%2Fb", "a%2Fb")]
    [TestCase("a%252Fb", "a%2Fb")]
    [TestCase("a%20b", "a b")]
    [TestCase("%C4%81", "ā")]
    public async Task The_value_of_a_parameter_is_decoded_once(string sent, string value)
    {
        await using var program = await OperatorProgram.Start();

        var (status, text) = await RawRequest.Send(program.OperatorAddress, "GET", $"/operator/test/things/{sent}", Good);

        Assert.That(status, Is.EqualTo(200), text);
        Assert.That(text, Does.Contain(JsonSerializer.Serialize(new { thing = value })));
    }
}
