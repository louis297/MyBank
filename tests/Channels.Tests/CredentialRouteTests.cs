using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using MyBank.Channels.Domain;
using MyBank.Channels.Tests.Support;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH7 R20: the three operator routes that issue, read and withdraw credentials, with the table of Channels in the operator
/// frame and a test database.
/// </summary>
public class CredentialRouteTests
{
    private const string Withdrawn = "/operator/channels/withdrawn-credentials";

    [Test]
    public async Task A_credential_is_issued_with_its_secret_once_and_no_log_entry_holds_it()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var (customer, request) = (await MadeCustomer(database.Channels), Request());

        var first = await program.Post(Credentials(customer), Asking(request));
        Assert.That((first.Status, first.Outcome), Is.EqualTo((HttpStatusCode.OK, "issued")), first.Body);
        var (id, secret) = Issued(first.Body);
        var again = await program.Post(Credentials(customer), Asking(request));

        Assert.That(Secret.TryOf(secret, out var read), Is.True);
        Assert.That(read!.Id.Text, Is.EqualTo(id));
        Assert.That((again.Status, again.Body), Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"alreadyIssued","credentialId":"{{id}}"}""")));
        Assert.That(program.Logs.Entries.Count(entry => entry.Message.Contains("ana", StringComparison.Ordinal) && entry.Message.Contains("/credentials", StringComparison.Ordinal)), Is.EqualTo(2), "one entry of the operator frame for each request");
        Assert.That(program.Logs.Entries.Select(entry => entry.Message), Has.None.Contains(secret[33..]));
    }

    [Test]
    public async Task Two_live_an_unknown_corporate_customer_and_a_request_id_reused_are_told()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var customer = await MadeCustomer(database.Channels);
        var other = await MadeCustomer(database.Channels);
        var request = Request();
        await program.Post(Credentials(customer), Asking(request));
        await program.Post(Credentials(customer), Asking(Request()));

        var third = await program.Post(Credentials(customer), Asking(Request()));
        var unknown = await program.Post(Credentials("nobody-here"), Asking(Request()));
        var reused = await program.Post(Credentials(other), Asking(request));

        Assert.That((third.Status, third.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"twoLive"}""")));
        Assert.That((unknown.Status, unknown.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"unknownCorporateCustomer"}""")));
        Assert.That(reused.Status, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(Kind(reused.Body), Is.EqualTo("requestIdReused"));
    }

    [Test]
    public async Task The_credentials_of_a_corporate_customer_are_read_with_no_secret_and_no_hash()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var customer = await MadeCustomer(database.Channels);
        Assert.That((await program.Get(Credentials(customer))).Body, Is.EqualTo("""{"outcome":"found","credentials":[]}"""));

        var issued = await program.Post(Credentials(customer), Asking(Request()));
        Assert.That(issued.Outcome, Is.EqualTo("issued"));
        var (id, _) = Issued(issued.Body);
        var live = await program.Get(Credentials(customer));
        await program.Post(Withdrawn, Id(id));
        var withdrawn = await program.Get(Credentials(customer));

        Assert.That((live.Status, live.Body), Is.EqualTo((
            HttpStatusCode.OK,
            $$"""{"outcome":"found","credentials":[{"credentialId":"{{id}}","issuedBy":"ana","issuedDateTime":"2026-12-22T09:30:00Z"}]}""")));
        Assert.That(withdrawn.Body, Is.EqualTo(
            $$"""{"outcome":"found","credentials":[{"credentialId":"{{id}}","issuedBy":"ana","issuedDateTime":"2026-12-22T09:30:00Z","withdrawnBy":"ana","withdrawnDateTime":"2026-12-22T09:30:00Z"}]}"""));
        Assert.That((await program.Get(Credentials("nobody-here"))).Body, Is.EqualTo("""{"outcome":"unknownCorporateCustomer"}"""));
    }

    [Test]
    public async Task A_credential_is_withdrawn_and_a_repeat_and_an_id_that_none_has_are_told_apart()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var issued = await program.Post(Credentials(await MadeCustomer(database.Channels)), Asking(Request()));
        Assert.That(issued.Outcome, Is.EqualTo("issued"));
        var (id, _) = Issued(issued.Body);

        var first = await program.Post(Withdrawn, Id(id));
        var again = await program.Post(Withdrawn, Id(id));
        var unknown = await program.Post(Withdrawn, Id(RandomNumberGenerator.GetHexString(32, lowercase: true)));

        Assert.That((first.Status, first.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"withdrawn"}""")));
        Assert.That((again.Status, again.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"alreadyWithdrawn"}""")));
        Assert.That((unknown.Status, unknown.Body), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"unknownCredential"}""")));
    }

    [Test]
    public async Task What_is_outside_its_form_answers_400_and_names_it()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var customer = await MadeCustomer(database.Channels);

        IsInvalid(await program.Post(Credentials(customer), "{}"), "requestId");
        IsInvalid(await program.Post(Credentials(customer), Asking(new string('r', 36))), "requestId");
        IsInvalid(await program.Post(Credentials(customer), $$"""{"requestId":"{{Request()}}","secret":"mine"}"""), "secret");
        IsInvalid(await program.Post(Credentials("Harbour"), Asking(Request())), "corporateCustomerId");
        IsInvalid(await program.Get(Credentials("Harbour")), "corporateCustomerId");
        IsInvalid(await program.Post(Withdrawn, Id(new string('a', 31))), "credentialId");
        Assert.That((await program.Get(Credentials(customer))).Body, Is.EqualTo("""{"outcome":"found","credentials":[]}"""));
    }

    [Test]
    public async Task With_no_operator_credential_each_answers_401()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        var customer = await MadeCustomer(database.Channels);
        program.Client.DefaultRequestHeaders.Authorization = null;

        Assert.That((await program.Get(Credentials(customer))).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await program.Post(Credentials(customer), Asking(Request()))).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await program.Post(Withdrawn, Id(new string('a', 32)))).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    private static string Request() => "r-" + RandomNumberGenerator.GetHexString(16, lowercase: true);

    private static string Credentials(string customer) => $"/operator/channels/corporate-customers/{customer}/credentials";

    private static string Asking(string request) => $$"""{"requestId":"{{request}}"}""";

    private static string Id(string id) => $$"""{"credentialId":"{{id}}"}""";

    private static (string Id, string Secret) Issued(string body)
    {
        using var json = JsonDocument.Parse(body);
        Assert.That(json.RootElement.EnumerateObject().Select(member => member.Name), Is.EqualTo(new[] { "outcome", "credentialId", "secret" }));
        return (json.RootElement.GetProperty("credentialId").GetString()!, json.RootElement.GetProperty("secret").GetString()!);
    }

    private static string? Kind(string body)
    {
        using var json = JsonDocument.Parse(body);
        return json.RootElement.TryGetProperty("kind", out var kind) ? kind.GetString() : null;
    }

    private static void IsInvalid((HttpStatusCode Status, string? Outcome, string Body) answer, string name)
    {
        Assert.That((answer.Status, Kind(answer.Body)), Is.EqualTo((HttpStatusCode.BadRequest, "invalidRequest")), answer.Body);
        Assert.That(answer.Body, Does.Contain(name));
    }
}
