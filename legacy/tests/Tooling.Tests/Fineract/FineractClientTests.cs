using System.Text;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG1 R15, R18: a request.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class FineractClientTests
{
    private const string Password = "Tz4mB-n8Qc2LxVr7Hd9KwE5g";
    private static readonly Uri Base = new("http://127.0.0.1:14480/fineract-provider/api/v1");

    private readonly CannedHandler _handler = new();
    private readonly TestTime _time = new();

    private FineractClient Client() => new(_handler, _time, Base, "default", "mifos", Password);

    [Test]
    public async Task A_request_carries_the_tenant_basic_authentication_and_accept_and_goes_below_the_base_address()
    {
        _handler.Always(200, "users");

        await Client().Send(HttpMethod.Get, "/users");

        var sent = _handler.Sent.Single();
        Assert.That(sent.Method, Is.EqualTo("GET"));
        Assert.That(sent.Uri.ToString(), Is.EqualTo("http://127.0.0.1:14480/fineract-provider/api/v1/users"));
        Assert.That(sent.Header("Fineract-Platform-TenantId"), Is.EqualTo("default"));
        Assert.That(sent.Header("Authorization"),
            Is.EqualTo("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("mifos:" + Password))));
        Assert.That(sent.Header("Accept"), Is.EqualTo("application/json"));
        Assert.That(sent.Body, Is.Null);
    }

    [Test]
    public async Task A_request_with_a_body_sends_it_as_JSON()
    {
        _handler.Always(200, "user-password-changed");

        await Client().Send(HttpMethod.Put, "/users/2", new JsonObject { ["firstname"] = "system" });

        var sent = _handler.Sent.Single();
        Assert.That(sent.ContentType, Is.EqualTo("application/json"));
        Assert.That(JsonNode.Parse(sent.Body!)!["firstname"]!.GetValue<string>(), Is.EqualTo("system"));
    }

    [Test]
    public async Task After_a_refusal_the_handler_was_sent_one_request()
    {
        _handler.Always(404, "resource-not-found");

        var result = await Client().Send(HttpMethod.Get, "/users/999");

        Assert.That(result, Is.TypeOf<Refusal>());
        Assert.That(_handler.Sent, Has.Count.EqualTo(1));
    }

    [TestCase(401, "other-shape-401")]
    [TestCase(404, "other-shape-404")]
    public async Task After_a_failure_the_handler_was_sent_one_request(int status, string body)
    {
        _handler.Always(status, body);

        await Assert.ThrowsAsync<FineractFailure>(() => Client().Send(HttpMethod.Get, "/users"));
        Assert.That(_handler.Sent, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_handler_that_never_answers_gives_unreachable_once_60_seconds_have_passed_and_not_before()
    {
        _handler.Never();

        var call = Client().Send(HttpMethod.Get, "/users");
        _time.Advance(TimeSpan.FromSeconds(59));
        await TestTime.Settle(call);
        Assert.That(call.IsCompleted, Is.False);

        _time.Advance(TimeSpan.FromSeconds(1));
        var failure = await Assert.ThrowsAsync<FineractFailure>(() => call);
        Assert.That(failure!.Kind, Is.EqualTo(FailureKind.Unreachable));
        Assert.That(_handler.Sent, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_handler_that_fails_to_connect_gives_unreachable()
    {
        _handler.Respond = (_, _) => throw new HttpRequestException("Connection refused (127.0.0.1:14480)");

        var failure = await Assert.ThrowsAsync<FineractFailure>(() => Client().Send(HttpMethod.Get, "/users"));

        Assert.That(failure!.Kind, Is.EqualTo(FailureKind.Unreachable));
        Assert.That(failure.Method, Is.EqualTo("GET"));
        Assert.That(failure.RequestPath, Is.EqualTo("/users"));
    }

    [TestCase(400, "password-policy-refused")]
    [TestCase(404, "resource-not-found")]
    [TestCase(401, "authentication-refused")]
    [TestCase(400, "other-shape-400")]
    [TestCase(500, "invalid-request-body")]
    public async Task No_refusal_and_no_failure_holds_the_password_or_the_request_body(int status, string body)
    {
        const string sentPassword = "Sent-Password-1";
        _handler.Always(status, body);
        var request = new JsonObject { ["password"] = sentPassword, ["repeatPassword"] = sentPassword };

        string text;
        try
        {
            var result = await Client().Send(HttpMethod.Put, "/users/1", request, holdsPassword: true);
            text = result.ToString() + string.Join(",", ((Refusal)result).Entries);
        }
        catch (FineractFailure failure)
        {
            text = failure.ToString();
        }

        Assert.That(text, Does.Not.Contain(sentPassword).And.Not.Contain(Password).And.Not.Contain("repeatPassword"));
    }
}
