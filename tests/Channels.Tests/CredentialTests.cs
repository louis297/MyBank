using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Configuration;
using MyBank.Channels.Frame;
using MyBank.Channels.Tests.Support;

namespace MyBank.Channels.Tests;

/// <summary>CH1 R19: the credential comes first.</summary>
public sealed class CredentialTests
{
    private const string Other = "other0123456789abcdefghijklmnopqrstu";

    public static IEnumerable<TestCaseData> BadAuthorizations()
    {
        yield return new TestCaseData((string?)null).SetName("No Authorization header");
        yield return new TestCaseData("Bearer").SetName("Bearer with nothing after it");
        yield return new TestCaseData("Bearer ").SetName("Bearer and a space with nothing after it");
        yield return new TestCaseData($"Bearer {Other}").SetName("A secret that is not configured");
        yield return new TestCaseData($"Bearer {FrameProgram.Secret[..^1]}w").SetName("A configured secret with one character changed");
        yield return new TestCaseData($"Bearer {FrameProgram.Secret} x").SetName("A configured secret with a space and more after it");
        yield return new TestCaseData($"Bearer  {FrameProgram.Secret}").SetName("Two spaces before a configured secret");
        yield return new TestCaseData($"Basic {FrameProgram.Secret}").SetName("The scheme Basic");
    }

    [TestCaseSource(nameof(BadAuthorizations))]
    public async Task A_request_with_no_good_credential_answers_401_unauthenticated(string? authorization)
    {
        await using var program = await Program(("local", FrameProgram.Secret));
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/things");
        if (authorization is not null)
        {
            Assert.That(request.Headers.TryAddWithoutValidation("Authorization", authorization), Is.True);
        }

        using var response = await program.Anonymous.SendAsync(request);

        await AssertUnauthenticated(response);
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task A_space_at_the_end_of_the_header_is_no_part_of_its_value()
    {
        // RFC 9110, section 5.5: white space around a field value is not part of it. The server drops it before the
        // frame sees the header, so the secret presented is the configured one.
        await using var program = await Program(("local", FrameProgram.Secret));

        var (status, text) = await RawRequest.Send(new Uri(program.Client.BaseAddress!, "/"), "GET", "/v1/things", $"Authorization: Bearer {FrameProgram.Secret} ");

        Assert.That(status, Is.EqualTo(200), text);
    }

    [Test]
    public async Task Two_authorization_headers_the_first_of_them_good_answer_401()
    {
        await using var program = await Program(("local", FrameProgram.Secret));
        var good = $"Authorization: Bearer {FrameProgram.Secret}";

        var (status, text) = await RawRequest.Send(new Uri(program.Client.BaseAddress!, "/"), "GET", "/v1/things", good, $"Authorization: Bearer {Other}");

        Assert.That(status, Is.EqualTo(401), text);
        Assert.That(text, Does.Contain("WWW-Authenticate: Bearer"));
        Assert.That(text, Does.Not.Contain(FrameProgram.Secret).And.Not.Contain(Other));
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [TestCase("bearer")]
    [TestCase("BEARER")]
    [TestCase("Bearer")]
    public async Task The_scheme_is_compared_without_regard_to_letter_case(string scheme)
    {
        await using var program = await Program(("local", FrameProgram.Secret));
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/things");
        request.Headers.Authorization = new AuthenticationHeaderValue(scheme, FrameProgram.Secret);

        using var response = await program.Anonymous.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task With_two_credentials_configured_each_is_good()
    {
        await using var program = await Program(("local", FrameProgram.Secret), ("second", Other));

        foreach (var secret in new[] { FrameProgram.Secret, Other })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/things");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
            using var response = await program.Anonymous.SendAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), secret);
        }
    }

    [TestCase("GET", "/v1/nothing")]
    [TestCase("PUT", "/v1/things")]
    [TestCase("GET", "/v2/things")]
    [TestCase("GET", "/v1/faults")]
    public async Task With_no_good_credential_a_request_learns_nothing_else(string method, string path)
    {
        await using var program = await Program(("local", FrameProgram.Secret));

        using var response = await program.Anonymous.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        await AssertUnauthenticated(response);
        Assert.That(response.Content.Headers.Allow, Is.Empty);
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task With_no_good_credential_no_byte_of_a_large_body_is_read()
    {
        await using var program = await Program(("local", FrameProgram.Secret));
        var body = new byte[10 * 1024 * 1024];
        Array.Fill(body, (byte)'x');
        using var content = new ByteArrayContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");

        using var response = await program.Anonymous.PostAsync("/v1/things", content);

        await AssertUnauthenticated(response);
        Assert.That(program.BodyBytesRead, Is.Zero);
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task With_no_credential_configured_every_request_answers_401()
    {
        await using var program = await Program();

        using var response = await program.Client.GetAsync("/v1/things");

        await AssertUnauthenticated(response);
    }

    private static Task<FrameProgram> Program(params (string Name, string Secret)[] credentials) =>
        FrameProgram.Start(credentials: new Credential(new ConfigurationBuilder().AddInMemoryCollection(StandInCredentialsTests.Configuration(credentials)).Build()));

    private static async Task AssertUnauthenticated(HttpResponseMessage response)
    {
        var body = await Responses.IsError(response, HttpStatusCode.Unauthorized, "unauthenticated");
        Assert.That(body.TryGetProperty("detail", out _), Is.False);
        Assert.That(response.Headers.WwwAuthenticate.Select(header => header.ToString()), Is.EqualTo(new[] { "Bearer" }));
        var text = response.Headers + "\n" + response.Content.Headers + "\n" + body;
        Assert.That(text, Does.Not.Contain(FrameProgram.Secret).And.Not.Contain(Other));
    }
}
