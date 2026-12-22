using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MyBank.Channels;

namespace MyBank.Contract.Tests;

/// <summary>CH1 R27 and CH3 R33: the check of a response, proved against responses that the test builds.</summary>
public sealed class ResponseCheckTests
{
    private const string Problem = "application/problem+json";
    private const string ListEntries = "listEntries";
    private static readonly ResponseCheck Check = ResponseCheck.Real();

    [Test]
    public async Task An_error_as_the_bank_writes_it_passes() =>
        Assert.That(await Check.Check(Error(HttpStatusCode.NotFound, "unknownRoute"), operation: null), Is.Empty);

    private static IEnumerable<TestCaseData> Examples() =>
        Directory.GetFiles(Path.Combine(RepositoryRoot.Find(), ContractPaths.Examples(1), ListEntries), "*.response.json")
            .Select(file => new TestCaseData(File.ReadAllText(file)).SetName($"The example {Path.GetFileName(file)} passes"));

    [TestCaseSource(nameof(Examples))]
    public async Task A_result_as_the_bank_writes_it_passes(string body)
    {
        using var response = Response(HttpStatusCode.OK, "application/json", body);

        Assert.That(await Check.Check(response, ListEntries), Is.Empty);
    }

    [TestCase("\"hasMore\": false", "\"hasMore\": false, \"note\": \"new\"", "note")]
    [TestCase(", \"kind\": \"ordinary\"", "", "/entries/0", "kind")]
    [TestCase("\"kind\": \"ordinary\"", "\"kind\": \"fee\"", "/entries/0/kind")]
    [TestCase("\"amount\": \"10.00\"", "\"amount\": 10.00", "/entries/0/amount/amount")]
    [TestCase("\"hasMore\": false", "\"hasMore\": false, \"checkedDateTime\": null", "/checkedDateTime")]
    public async Task A_result_that_is_not_as_the_description_has_it_is_a_failure_that_names_the_place(string old, string changed, params string[] words)
    {
        const string page =
            """
            { "entries": [ { "entryId": "a1", "direction": "CRDT", "amount": { "amount": "10.00", "currency": "NZD" },
            "bookingDate": "2026-12-22", "valueDate": "2026-12-22", "kind": "ordinary" } ],
            "cursor": "abc", "hasMore": false, "statementBalance": { "amount": "10.50", "currency": "NZD" } }
            """;
        using var good = Response(HttpStatusCode.OK, "application/json", page);
        Assert.That(await Check.Check(good, ListEntries), Is.Empty, "the page before the change");
        using var response = Response(HttpStatusCode.OK, "application/json", page.Replace(old, changed, StringComparison.Ordinal));

        await AssertFailure(response, ListEntries, ["EntryPage", .. words]);
    }

    [TestCase(null)]
    [TestCase("listThings")]
    public async Task A_result_of_no_operation_of_the_description_is_a_failure(string? operation)
    {
        using var response = Response(HttpStatusCode.OK, "application/json", """{ "things": [] }""");

        await AssertFailure(response, operation, ["operation"]);
    }

    [Test]
    public async Task A_response_with_no_version_header_is_a_failure()
    {
        using var response = Error(HttpStatusCode.NotFound, "unknownRoute");
        response.Headers.Remove(ContractVersion.Header);

        await AssertFailure(response, ContractVersion.Header);
    }

    [Test]
    public async Task A_response_with_another_version_is_a_failure()
    {
        using var response = Error(HttpStatusCode.NotFound, "unknownRoute");
        response.Headers.Remove(ContractVersion.Header);
        response.Headers.Add(ContractVersion.Header, "0.0.9");

        await AssertFailure(response, "0.0.9");
    }

    [Test]
    public async Task A_response_without_no_store_is_a_failure()
    {
        using var response = Error(HttpStatusCode.NotFound, "unknownRoute");
        response.Headers.CacheControl = new CacheControlHeaderValue { MaxAge = TimeSpan.FromMinutes(1) };

        await AssertFailure(response, "no-store");
    }

    [Test]
    public async Task An_error_as_application_json_is_a_failure()
    {
        using var response = Response(HttpStatusCode.NotFound, "application/json", Body(404, "unknownRoute"));

        await AssertFailure(response, "application/json");
    }

    [Test]
    public async Task An_error_with_a_member_that_the_description_does_not_have_is_a_failure()
    {
        using var response = Response(HttpStatusCode.NotFound, Problem, Body(404, "unknownRoute", "\"type\": \"about:blank\", "));

        await AssertFailure(response, "Error");
    }

    [Test]
    public async Task An_error_whose_status_is_not_the_status_of_the_response_is_a_failure()
    {
        using var response = Response(HttpStatusCode.NotFound, Problem, Body(405, "unknownRoute"));

        await AssertFailure(response, "405");
    }

    [Test]
    public async Task Unknown_route_with_the_status_400_is_a_failure()
    {
        using var response = Error(HttpStatusCode.BadRequest, "unknownRoute");

        await AssertFailure(response, "unknownRoute", "400");
    }

    [Test]
    public async Task A_401_without_www_authenticate_is_a_failure()
    {
        using var response = Error(HttpStatusCode.Unauthorized, "unauthenticated");
        response.Headers.WwwAuthenticate.Clear();

        await AssertFailure(response, "WWW-Authenticate");
    }

    [Test]
    public async Task A_405_without_allow_is_a_failure()
    {
        using var response = Error(HttpStatusCode.MethodNotAllowed, "unknownRoute");
        response.Content.Headers.Allow.Clear();

        await AssertFailure(response, "Allow");
    }

    [Test]
    public async Task A_status_204_is_a_failure()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.NoContent);
        Headers(response);

        await AssertFailure(response, "204");
    }

    private static Task AssertFailure(HttpResponseMessage response, params string[] words) => AssertFailure(response, null, words);

    private static async Task AssertFailure(HttpResponseMessage response, string? operation, string[] words)
    {
        var failures = await Check.Check(response, operation);
        Assert.That(
            failures.Any(failure => words.All(word => failure.Contains(word, StringComparison.Ordinal))),
            Is.True,
            $"No failure that says {string.Join(", ", words)}. The failures:\n{string.Join("\n", failures)}");
    }

    /// <summary>An error as the bank writes it, with the headers of its status.</summary>
    private static HttpResponseMessage Error(HttpStatusCode status, string kind)
    {
        var response = Response(status, Problem, Body((int)status, kind));
        if (status == HttpStatusCode.Unauthorized)
        {
            response.Headers.WwwAuthenticate.Add(new AuthenticationHeaderValue("Bearer"));
        }

        if (status == HttpStatusCode.MethodNotAllowed)
        {
            response.Content.Headers.Allow.Add("GET");
        }

        return response;
    }

    private static HttpResponseMessage Response(HttpStatusCode status, string mediaType, string body)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
        Headers(response);
        return response;
    }

    private static void Headers(HttpResponseMessage response)
    {
        response.Headers.Add(ContractVersion.Header, ContractVersion.Landed);
        response.Headers.CacheControl = new CacheControlHeaderValue { NoStore = true };
    }

    private static string Body(int status, string kind, string more = "") =>
        $$"""{ {{more}}"status": {{status}}, "kind": "{{kind}}", "title": "A title.", "traceId": "0af7651916cd43dd8448eb211c80319c" }""";
}
