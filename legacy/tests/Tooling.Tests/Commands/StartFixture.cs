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

    [SetUp]
    public void Defaults()
    {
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
