using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH1 R27 and R29: bank-api, started as a process of its own, once for each backend. Every response passes through
/// the check of R27 before the test looks at it.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class BankApiTests(string backend)
{
    private static readonly ResponseCheck Check = ResponseCheck.Real();
    private BankApi _bank = null!;

    [OneTimeSetUp]
    public async Task Start() => _bank = await BankApi.Start(backend);

    [OneTimeTearDown]
    public async Task Stop() => await _bank.DisposeAsync();

    [Test]
    public async Task With_no_credential_a_request_answers_401_unauthenticated()
    {
        var (status, kind) = await Send(HttpMethod.Get, "/v1/accounts", authorization: null);

        Assert.That((status, kind), Is.EqualTo((HttpStatusCode.Unauthorized, "unauthenticated")));
    }

    [Test]
    public async Task With_a_wrong_credential_a_request_answers_401_unauthenticated()
    {
        var (status, kind) = await Send(HttpMethod.Get, "/v1/accounts", new AuthenticationHeaderValue("Bearer", "wrong" + _bank.Secret[5..]));

        Assert.That((status, kind), Is.EqualTo((HttpStatusCode.Unauthorized, "unauthenticated")));
    }

    [TestCase("GET", "/v1/accounts")]
    [TestCase("POST", "/v1/payments")]
    [TestCase("GET", "/v2/accounts")]
    public async Task With_the_tests_credential_a_path_that_is_no_route_answers_404_unknown_route(string method, string path)
    {
        var (status, kind) = await Send(new HttpMethod(method), path, new AuthenticationHeaderValue("Bearer", _bank.Secret));

        Assert.That((status, kind), Is.EqualTo((HttpStatusCode.NotFound, "unknownRoute")));
    }

    /// <summary>Sends a request, passes the response through the check of R27, and gives back its status and kind.</summary>
    private async Task<(HttpStatusCode Status, string? Kind)> Send(HttpMethod method, string path, AuthenticationHeaderValue? authorization)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = authorization;
        using var response = await _bank.Process.Client.SendAsync(request);

        var failures = await Check.Check(response, operation: null);
        Assert.That(failures, Is.Empty, $"{method} {path}:\n{string.Join("\n", failures)}");

        var text = await response.Content.ReadAsStringAsync();
        Assert.That(text, Does.Not.Contain(_bank.Secret));
        string? kind = null;
        if (text.Length > 0)
        {
            using var body = JsonDocument.Parse(text);
            kind = body.RootElement.TryGetProperty("kind", out var found) ? found.GetString() : null;
        }

        return (response.StatusCode, kind);
    }
}
