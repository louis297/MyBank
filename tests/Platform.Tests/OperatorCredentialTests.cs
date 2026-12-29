using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Tests.Support;
using MyBank.Platform.Operator;
using MyBank.Platform.Tests.Support;
using static MyBank.Platform.Tests.Support.OperatorResponses;

namespace MyBank.Platform.Tests;

/// <summary>CH2 R56 and R60: the operator credential comes first, and opens every operator route.</summary>
public class OperatorCredentialTests
{
    private const string Other = "ben0123456789abcdefghijklmnopqrstuvw";

    private static IEnumerable<TestCaseData> NotGood()
    {
        yield return new TestCaseData((object)new[] { "Accept: */*" }).SetName("No Authorization header");
        yield return new TestCaseData((object)new[] { "Authorization: Bearer" }).SetName("Bearer with nothing after it");
        yield return new TestCaseData((object)new[] { "Authorization: Bearer cat0123456789abcdefghijklmnopqrstuvw" }).SetName("A secret that is not configured");
        yield return new TestCaseData((object)new[] { "Authorization: Bearer ana0123456789abcdefghijklmnopqrstuvx" }).SetName("A configured secret with one character changed");
        yield return new TestCaseData((object)new[] { "Authorization: Basic " + OperatorProgram.Secret }).SetName("The scheme Basic");
        yield return new TestCaseData((object)new[] { "Authorization: Bearer " + OperatorProgram.Secret, "Authorization: Bearer " + Other }).SetName("Two Authorization headers, the first good");
    }

    [TestCaseSource(nameof(NotGood))]
    public async Task A_request_with_no_good_credential_answers_401_unauthenticated(string[] headers)
    {
        await using var program = await OperatorProgram.Start(OperatorProgram.Credentials(("ana", OperatorProgram.Secret), ("ben", Other)));

        var (status, text) = await RawRequest.Send(program.OperatorAddress, "GET", "/operator/test/things", headers);

        Assert.That(status, Is.EqualTo(401));
        Assert.That(text, Does.Contain("WWW-Authenticate: Bearer").And.Contain("Cache-Control: no-store"));
        Assert.That(text, Does.Contain("\"kind\":\"unauthenticated\"").And.Not.Contain("\"detail\""));
        Assert.That(text, Does.Not.Contain(OperatorProgram.Secret).And.Not.Contain(Other));
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [TestCase("bearer")]
    [TestCase("BEARER")]
    public async Task The_scheme_in_any_letter_case_is_good(string scheme)
    {
        await using var program = await OperatorProgram.Start();

        var (status, _) = await RawRequest.Send(program.OperatorAddress, "GET", "/operator/test/things", $"Authorization: {scheme} {OperatorProgram.Secret}");

        Assert.That(status, Is.EqualTo(200));
    }

    [TestCase("ana", OperatorProgram.Secret)]
    [TestCase("ben", Other)]
    public async Task With_two_credentials_each_is_good_and_the_route_is_given_its_name(string name, string secret)
    {
        await using var program = await OperatorProgram.Start(OperatorProgram.Credentials(("ana", OperatorProgram.Secret), ("ben", Other)));
        using var client = new HttpClient { BaseAddress = program.OperatorAddress };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);

        using var response = await client.GetAsync("/operator/test/things");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("operatorName").GetString(), Is.EqualTo(name));
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(text, Does.Not.Contain(OperatorProgram.Secret).And.Not.Contain(Other));
    }

    [TestCase("GET", "/operator/test/nothing")]
    [TestCase("PUT", "/operator/test/things")]
    [TestCase("GET", "/operator/test/faults")]
    public async Task The_credential_comes_before_the_path_and_the_route(string method, string path)
    {
        await using var program = await OperatorProgram.Start();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        using var response = await program.Anonymous.SendAsync(request);

        await IsError(response, HttpStatusCode.Unauthorized, "unauthenticated");
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task With_no_good_credential_no_byte_of_a_large_body_is_read()
    {
        await using var program = await OperatorProgram.Start();
        var body = new byte[10 * 1024 * 1024];
        Array.Fill(body, (byte)'x');
        using var content = new ByteArrayContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");

        using var response = await program.Anonymous.PostAsync("/operator/test/things", content);

        await IsError(response, HttpStatusCode.Unauthorized, "unauthenticated");
        Assert.That(program.BodyBytesRead, Is.Zero);
        Assert.That(program.RoutesCalled, Is.Zero);
    }

    [Test]
    public async Task With_no_operator_credential_configured_every_request_answers_401()
    {
        await using var program = await OperatorProgram.Start(new Dictionary<string, string?>());

        using var things = await program.Client.GetAsync("/operator/test/things");
        using var post = await program.Client.PostAsync("/operator/test/things", new StringContent("{\"name\": \"a\"}", Encoding.UTF8, "application/json"));

        await IsError(things, HttpStatusCode.Unauthorized, "unauthenticated");
        await IsError(post, HttpStatusCode.Unauthorized, "unauthenticated");
    }

    [Test]
    public async Task The_log_names_the_operator_of_a_good_credential_and_no_one_for_another_and_never_a_secret()
    {
        await using var program = await OperatorProgram.Start();

        (await program.Client.GetAsync("/operator/test/things")).Dispose();
        (await program.Anonymous.GetAsync("/operator/test/things")).Dispose();

        var entries = program.Logs.Entries.Where(entry => entry.Level == LogLevel.Information && entry.Category.Contains("Operator", StringComparison.Ordinal)).ToList();
        Assert.That(entries, Has.Count.EqualTo(2));
        Assert.That(entries[0].Message, Does.Contain("ana").And.Contain("200"));
        Assert.That(entries[1].Message, Does.Contain("401").And.Not.Contain("ana"));
        Assert.That(program.Logs.Entries.Select(entry => entry.Message), Has.None.Contain(OperatorProgram.Secret));
    }

    [Test]
    public void One_credential_in_its_form_is_no_problem()
    {
        Assert.That(OperatorCredentials.Check(Configuration(("local", "abcdefghijABCDEFGHIJ0123456789ab"))), Is.Empty);
    }

    [TestCase("local", 31, 'a')]
    [TestCase("local", 129, 'a')]
    [TestCase("local", 32, ' ')]
    [TestCase("abcdefghijabcdefghijabcdefghijabcdef", 32, 'a')]
    public void A_name_or_a_secret_outside_its_form_is_a_problem_that_names_the_variable_and_not_the_secret(string name, int length, char filler)
    {
        var secret = "s" + new string(filler, length - 2) + "s";

        var problems = OperatorCredentials.Check(Configuration((name, secret)));

        Assert.That(problems, Has.Count.EqualTo(1));
        Assert.That(problems[0], Does.Contain($"Operator__Credentials__{name}").And.Not.Contain(secret));
    }

    [TestCase("eod")]
    [TestCase("EOD")]
    public void A_name_that_the_bank_records_for_itself_is_a_problem_in_any_letter_case(string name)
    {
        var problems = OperatorCredentials.Check(Configuration((name, OperatorProgram.Secret)), "eod");

        Assert.That(problems, Has.Count.EqualTo(1));
        Assert.That(problems[0], Does.Contain($"Operator__Credentials__{name}").And.Not.Contain(OperatorProgram.Secret));
        Assert.That(OperatorCredentials.Check(Configuration((name + "-1", OperatorProgram.Secret)), "eod"), Is.Empty);
    }

    [Test]
    public void Two_names_with_one_secret_are_a_problem_that_names_both()
    {
        var problems = OperatorCredentials.Check(Configuration(("ana", OperatorProgram.Secret), ("ben", OperatorProgram.Secret)));

        Assert.That(problems, Has.Count.EqualTo(1));
        Assert.That(problems[0], Does.Contain("Operator__Credentials__ana").And.Contain("Operator__Credentials__ben").And.Not.Contain(OperatorProgram.Secret));
    }

    private static IConfiguration Configuration(params (string Name, string Secret)[] credentials) =>
        new ConfigurationBuilder().AddInMemoryCollection(OperatorProgram.Credentials(credentials)).Build();
}
