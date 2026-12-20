namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// The defaults of the tests of <c>start</c>, <c>backup</c> and <c>restore</c> (LG1, "Test list", R22 to R26): the
/// stand-in for Docker succeeds at everything and lists no database, the health route answers UP, and Fineract
/// accepts the store's password. Compose names the two pinned images, and <c>pg_dump</c> gives bytes of the test's.
/// </summary>
public abstract class LegacyBankFixture : CommandFixture
{
    public const string StartDb = "up --detach --wait --wait-timeout 120 db";
    public const string ListDatabases = "exec -T db psql -U fineract -d postgres -A -t -c SELECT datname FROM pg_database";
    public const string CreateTenants = "exec -T db createdb -U fineract -O fineract fineract_tenants";
    public const string CreateDefault = "exec -T db createdb -U fineract -O fineract fineract_default";
    public const string StartFineract = "up --detach fineract";
    public const string Config = "config --format json";
    public const string DbImage = "postgres@sha256:7e32e9833a6fb1c92c32552794cb6ed569d51b445a54907d35fc112ef39684db";
    public const string FineractImage = "apache/fineract@sha256:697eb36d4ff4f5b7c3b86766c03303cb4ebd1bf35611e3a390297f3af84bac60";

    public static string Dump(string database) => $"exec -T db pg_dump -U fineract -Fc {database}";

    /// <summary>The bytes pg_dump gives for each database.</summary>
    protected Dictionary<string, byte[]> Dumps { get; } = new()
    {
        ["fineract_tenants"] = [0x50, 0x47, 0x44, 0x4d, 0x50, 1, 2, 3],
        ["fineract_default"] = [0x50, 0x47, 0x44, 0x4d, 0x50, 4, 5, 6, 7, 8, 9],
    };

    /// <summary>The images Compose names for the two services.</summary>
    protected Dictionary<string, string> Images { get; } = new() { ["db"] = DbImage, ["fineract"] = FineractImage };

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

    /// <summary>What GET /users gives. By default the canned answer.</summary>
    protected Func<HttpResponseMessage> ListUsers { get; set; } = () => CannedHandler.CannedResponse(200, "users");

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
                return Task.FromResult(ListUsers());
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

            if (call.Compose == ListDatabases)
            {
                return FakeDocker.Gives(string.Join('\n', Databases) + "\n");
            }

            if (call.Compose == Config)
            {
                var services = new System.Text.Json.Nodes.JsonObject();
                foreach (var (service, image) in Images)
                {
                    services[service] = new System.Text.Json.Nodes.JsonObject { ["image"] = image, ["restart"] = "unless-stopped" };
                }

                return FakeDocker.Gives(new System.Text.Json.Nodes.JsonObject { ["name"] = "mybank-legacy", ["services"] = services }.ToJsonString());
            }

            var dump = Dumps.Keys.FirstOrDefault(database => call.Compose == Dump(database));
            return dump is null ? DockerResult.Success() : FakeDocker.Gives(Dumps[dump]);
        };
    }
}
