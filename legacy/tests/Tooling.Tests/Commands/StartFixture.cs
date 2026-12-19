namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// The defaults of the tests of <c>start</c> (LG1, "Test list", R22 to R26): the stand-in for Docker succeeds at
/// everything and lists no database, the health route answers UP, and Fineract accepts the store's password.
/// </summary>
public abstract class StartFixture : CommandFixture
{
    public const string StartDb = "up --detach --wait --wait-timeout 120 db";
    public const string ListDatabases = "exec -T db psql -U fineract -d postgres -A -t -c SELECT datname FROM pg_database";
    public const string CreateTenants = "exec -T db createdb -U fineract -O fineract fineract_tenants";
    public const string CreateDefault = "exec -T db createdb -U fineract -O fineract fineract_default";
    public const string StartFineract = "up --detach fineract";

    /// <summary>The databases the server lists.</summary>
    protected List<string> Databases { get; } = ["postgres", "template0", "template1", "fineract"];

    /// <summary>A failure to give back for a call, by its Compose arguments.</summary>
    protected Dictionary<string, DockerResult> Failures { get; } = [];

    public const string HealthUri = "http://127.0.0.1:14480/fineract-provider/actuator/health";

    /// <summary>What the health route gives, try by try. By default UP.</summary>
    protected Func<int, HttpResponseMessage> Health { get; set; } = _ => CannedHandler.CannedResponse(200, "health-up");

    /// <summary>The requests sent to the health route.</summary>
    protected IEnumerable<SentRequest> HealthRequests => Network.Sent.Where(sent => sent.Uri.ToString() == HealthUri);

    /// <summary>Runs <c>start</c> and moves the test's time on, two seconds at a time, while it waits.</summary>
    protected async Task<int> RunStart(TimeSpan? limit = null)
    {
        var run = Run("start");
        await Time.RunUntil(run, TimeSpan.FromSeconds(2), limit ?? TimeSpan.FromSeconds(700));
        return await run;
    }

    /// <summary>The key in the canned sign-in, which is the credential itself.</summary>
    public const string CannedKey = "bWlmb3M6Q2FubmVkLUtleS05";

    /// <summary>Whether Fineract accepts a sign-in of mifos with this password. By default the store's.</summary>
    protected Func<string, bool> SignIn { get; set; } = null!;

    /// <summary>What a PUT to /users/{id} gives. By default the canned answer.</summary>
    protected Func<int, HttpResponseMessage> PutUser { get; set; } = _ => CannedHandler.CannedResponse(200, "user-password-changed");

    /// <summary>The requests sent to Fineract's API, health route left out, as method and path.</summary>
    protected IEnumerable<string> ApiRequests =>
        Network.Sent.Where(sent => sent.Uri.ToString() != HealthUri).Select(sent => $"{sent.Method} {sent.Uri.AbsolutePath["/fineract-provider/api/v1".Length..]}");

    [SetUp]
    public void Defaults()
    {
        Secrets.Add(CannedKey);
        SignIn = password => password == Store.Find(PasswordName.Api);
        var tries = 0;
        Network.Respond = (sent, _) =>
        {
            if (sent.Uri.ToString() == HealthUri)
            {
                return Task.FromResult(Health(++tries));
            }

            var path = sent.Uri.AbsolutePath;
            if (sent.Method == "POST" && path.EndsWith("/authentication", StringComparison.Ordinal))
            {
                var password = System.Text.Json.Nodes.JsonNode.Parse(sent.Body!)!["password"]!.GetValue<string>();
                return Task.FromResult(SignIn(password)
                    ? CannedHandler.CannedResponse(200, "authentication-accepted")
                    : CannedHandler.CannedResponse(401, "authentication-refused"));
            }

            if (sent.Method == "GET" && path.EndsWith("/users", StringComparison.Ordinal))
            {
                return Task.FromResult(CannedHandler.CannedResponse(200, "users"));
            }

            if (sent.Method == "PUT" && path.Contains("/users/", StringComparison.Ordinal))
            {
                return Task.FromResult(PutUser(int.Parse(path[(path.LastIndexOf('/') + 1)..], System.Globalization.CultureInfo.InvariantCulture)));
            }

            return Task.FromResult(CannedHandler.CannedResponse(404, "other-shape-404"));
        };

        Docker.Respond = call =>
        {
            if (Failures.TryGetValue(call.Compose, out var failure))
            {
                return failure;
            }

            return call.Compose == ListDatabases
                ? FakeDocker.Gives(string.Join('\n', Databases) + "\n")
                : DockerResult.Success();
        };
    }
}
