using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG1 R4: the live checks of LG1. They run against the Fineract that <c>start</c> brought up, only when
/// <c>MYBANK_LEGACY_TEST_FINERACT</c> holds the address it listens at. Each uses the real client. None writes.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class LiveChecks
{
    public const string Variable = "MYBANK_LEGACY_TEST_FINERACT";

    private Uri _origin = null!;
    private Uri _api = null!;
    private SocketsHttpHandler _network = null!;

    /// <summary>Why a live check is skipped when the variable is not set.</summary>
    public const string SkipReason =
        $"A live check runs only when {Variable} holds the address Fineract listens at, such as http://127.0.0.1:14480.";

    /// <summary>The address the variable holds. Without it the check is skipped, with a reason that names it.</summary>
    public static Uri AddressOrSkip()
    {
        var address = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrWhiteSpace(address))
        {
            Assert.Ignore(SkipReason);
        }

        return new Uri(address!);
    }

    /// <summary>The password store's api password.</summary>
    public static string StoreApiPassword() =>
        new PasswordStore(PasswordStore.DefaultPath(), CryptographicRandom.Instance).Find(PasswordName.Api)
        ?? throw new InvalidOperationException("The password store has no api password: run start first.");

    [SetUp]
    public void FindFineract()
    {
        _origin = AddressOrSkip();
        _api = new Uri(_origin, "/fineract-provider/api/v1");
        _network = new SocketsHttpHandler();
    }

    [TearDown]
    public void Close() => _network?.Dispose();

    private FineractClient Client(string password) => new(_network, TimeProvider.System, _api, "default", "mifos", password);

    private static JsonObject SignInBody(string password) => new() { ["username"] = "mifos", ["password"] = password };

    [Test]
    public async Task The_health_route_answers_UP()
    {
        using var http = new HttpClient(_network, disposeHandler: false);

        using var response = await http.GetAsync(new Uri(_origin, "/fineract-provider/actuator/health"));

        Assert.That((int)response.StatusCode, Is.EqualTo(200));
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
        Assert.That(body.RootElement.GetProperty("status").GetString(), Is.EqualTo("UP"));
    }

    [Test]
    public async Task The_stores_api_password_signs_in_and_users_lists_mifos()
    {
        var client = Client(StoreApiPassword());

        var signIn = await client.Send(HttpMethod.Post, "/authentication", SignInBody(StoreApiPassword()), holdsPassword: true);
        var users = await client.Send(HttpMethod.Get, "/users");

        Assert.That(((Answer)signIn).Body.GetProperty("authenticated").GetBoolean(), Is.True);
        Assert.That(((Answer)users).Body.EnumerateArray().Select(user => user.GetProperty("username").GetString()), Has.Member("mifos"));
    }

    [Test]
    public async Task A_password_made_for_the_check_is_a_refused_credential_at_sign_in_and_at_users()
    {
        var made = PasswordMaker.Make(CryptographicRandom.Instance);
        var client = Client(made);

        var signIn = await Assert.ThrowsAsync<FineractFailure>(() => client.Send(HttpMethod.Post, "/authentication", SignInBody(made), holdsPassword: true));
        var users = await Assert.ThrowsAsync<FineractFailure>(() => client.Send(HttpMethod.Get, "/users"));

        Assert.That(signIn!.Kind, Is.EqualTo(FailureKind.CredentialRefused));
        Assert.That(users!.Kind, Is.EqualTo(FailureKind.CredentialRefused));
    }

    [Test]
    public async Task The_images_credential_is_refused()
    {
        var failure = await Assert.ThrowsAsync<FineractFailure>(() =>
            Client("password").Send(HttpMethod.Post, "/authentication", SignInBody("password"), holdsPassword: true));

        Assert.That(failure!.Kind, Is.EqualTo(FailureKind.CredentialRefused));
    }

    [Test]
    public async Task A_user_that_does_not_exist_is_a_refusal_404_resource_not_found()
    {
        var result = await Client(StoreApiPassword()).Send(HttpMethod.Get, "/users/2147483647");

        var refusal = (Refusal)result;
        Assert.That(refusal.Status, Is.EqualTo(404));
        Assert.That(refusal.Code, Is.EqualTo("error.msg.resource.not.found"));
    }

    [Test]
    public async Task A_path_that_does_not_exist_is_a_failure_unexpected_404()
    {
        var failure = await Assert.ThrowsAsync<FineractFailure>(() => Client(StoreApiPassword()).Send(HttpMethod.Get, "/nosuchthing"));

        Assert.That(failure!.Kind, Is.EqualTo(FailureKind.Unexpected));
        Assert.That(failure.Status, Is.EqualTo(404));
    }

    [Test]
    public async Task A_request_without_the_tenant_header_is_a_failure_unexpected()
    {
        using var http = new HttpClient(_network, disposeHandler: false);
        using var request = new HttpRequestMessage(HttpMethod.Get, _api.AbsoluteUri + "/users");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("mifos:" + StoreApiPassword())));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        var (status, body) = await FineractClient.Exchange(http, TimeProvider.System, request, "GET", "/users");
        var failure = Assert.Throws<FineractFailure>(() => ResponseReader.Read("GET", "/users", status, body, holdsPassword: false));

        Assert.That(failure!.Kind, Is.EqualTo(FailureKind.Unexpected));
    }
}
