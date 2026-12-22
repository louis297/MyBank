using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace MyBank.Contract.Tests;

/// <summary>
/// CH1 R27 and R29: what bank-api answers with and without a credential, once for each backend, in the bank under test
/// that the tests share (CH3 R29). Every response passes through the check of R27 before the test looks at it.
/// </summary>
[TestFixtureSource(typeof(Backends), nameof(Backends.All))]
public sealed class BankApiTests(string backend)
{
    [Test]
    public async Task With_no_credential_a_request_answers_401_unauthenticated()
    {
        var (status, kind) = await Send(HttpMethod.Get, "/v1/accounts", authorization: null);

        Assert.That((status, kind), Is.EqualTo((HttpStatusCode.Unauthorized, "unauthenticated")));
    }

    [Test]
    public async Task With_a_wrong_credential_a_request_answers_401_unauthenticated()
    {
        var (status, kind) = await Send(HttpMethod.Get, "/v1/accounts", new AuthenticationHeaderValue("Bearer", "wrong-secret-of-nobody-at-all-000"));

        Assert.That((status, kind), Is.EqualTo((HttpStatusCode.Unauthorized, "unauthenticated")));
    }

    [TestCase("GET", "/v1/accounts")]
    [TestCase("POST", "/v1/payments")]
    [TestCase("GET", "/v2/accounts")]
    public async Task With_the_tests_credential_a_path_that_is_no_route_answers_404_unknown_route(string method, string path)
    {
        var (status, kind) = await Send(new HttpMethod(method), path, BankUnderTest.First);

        Assert.That((status, kind), Is.EqualTo((HttpStatusCode.NotFound, "unknownRoute")));
    }

    private async Task<(HttpStatusCode Status, string? Kind)> Send(HttpMethod method, string path, AuthenticationHeaderValue? authorization)
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await (await BankUnderTest.Shared(backend)).Send(authorization, request, operation: null);
        return (response.StatusCode, await Kind(response));
    }

    private async Task<(HttpStatusCode Status, string? Kind)> Send(HttpMethod method, string path, string credential)
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await (await BankUnderTest.Shared(backend)).Send(credential, request, operation: null);
        return (response.StatusCode, await Kind(response));
    }

    private static async Task<string?> Kind(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("kind").GetString();
    }
}
