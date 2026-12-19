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

    [SetUp]
    public void Defaults()
    {
        var tries = 0;
        Network.Respond = (sent, _) =>
        {
            if (sent.Uri.ToString() == HealthUri)
            {
                return Task.FromResult(Health(++tries));
            }

            return Task.FromResult(sent.PathAndQuery.EndsWith("/authentication", StringComparison.Ordinal)
                ? CannedHandler.CannedResponse(200, "authentication-accepted")
                : CannedHandler.CannedResponse(404, "other-shape-404"));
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
