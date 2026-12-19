using System.Text.Json;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// The steps <c>start</c> and <c>restore</c> share (LG1 R22 to R25): the database server, Fineract, the credential.
/// Each step that changes something adds a line to <see cref="Changes"/>.
/// </summary>
public sealed class LegacyBank
{
    public static readonly string[] DatabaseNames = ["fineract_tenants", "fineract_default"];

    private const string Role = "fineract";

    private static readonly TimeSpan ReadyInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ReadyLimit = TimeSpan.FromSeconds(600);

    private readonly ToolingContext _context;

    public LegacyBank(ToolingContext context)
    {
        _context = context;
        Store = new PasswordStore(context.StorePath, context.Random);
    }

    public PasswordStore Store { get; }

    /// <summary>What was changed, one line each, in order.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Compose with the store's database password, made first if the store lacks it.</summary>
    public Compose Compose => new(_context.Docker, _context.LegacyFolder, Store.Get(PasswordName.Database));

    /// <summary>Makes the passwords the store lacks (R12, R23).</summary>
    public void MakePasswords()
    {
        foreach (var name in Enum.GetValues<PasswordName>())
        {
            if (Store.Find(name) is null)
            {
                Store.Get(name);
                Changes.Add($"Made the {name.ToString().ToLowerInvariant()} password and wrote it to {Store.Path}.");
            }
        }
    }

    /// <summary>
    /// R23: starts <c>db</c> and waits until it is healthy, for at most 120 seconds. With
    /// <paramref name="createDatabases"/>, creates each of the two databases the server does not have, empty and
    /// owned by <c>fineract</c>.
    /// </summary>
    public async Task StartDatabaseServer(bool createDatabases)
    {
        await Compose.Require("Starting the database server", "up", "--detach", "--wait", "--wait-timeout", "120", "db");
        if (!createDatabases)
        {
            return;
        }

        var present = await ListDatabases();
        foreach (var name in DatabaseNames.Where(name => !present.Contains(name)))
        {
            await Compose.Require($"Creating the database {name}", Exec("createdb", "-U", Role, "-O", Role, name));
            Changes.Add($"Created the empty database {name}.");
        }
    }

    /// <summary>R24: starts <c>fineract</c> and waits until its health route says it is up.</summary>
    public async Task StartFineract()
    {
        await Compose.Require("Starting Fineract", "up", "--detach", "fineract");
        await WaitUntilReady();
    }

    /// <summary>
    /// R24: asks the health route every 2 seconds, for at most 600 seconds. Fineract is ready when the answer has the
    /// status 200 and a JSON body whose status is UP. Anything else, and no response, means not yet.
    /// </summary>
    public async Task WaitUntilReady()
    {
        var time = _context.Time;
        var started = time.GetTimestamp();
        using var http = new HttpClient(_context.Network, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        while (!await IsReady(http))
        {
            if (time.GetElapsedTime(started) >= ReadyLimit)
            {
                throw new ToolingException(
                    $"Fineract did not become ready within {ReadyLimit.TotalSeconds} seconds. docker logs mybank-fineract shows why.");
            }

            await Task.Delay(ReadyInterval, time);
        }
    }

    private async Task<bool> IsReady(HttpClient http)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, FineractAddress.Health);
        try
        {
            var (status, body) = await FineractClient.Exchange(http, _context.Time, request, "GET", FineractAddress.Health.AbsolutePath);
            if (status != 200)
            {
                return false;
            }

            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("status", out var value)
                && value.ValueKind == JsonValueKind.String
                && value.GetString() == "UP";
        }
        catch (Exception exception) when (exception is FineractFailure or JsonException)
        {
            return false;
        }
    }

    /// <summary>The names of the databases the server has.</summary>
    public async Task<HashSet<string>> ListDatabases()
    {
        var listed = await Compose.Require(
            "Listing the databases", Exec("psql", "-U", Role, "-d", "postgres", "-A", "-t", "-c", "SELECT datname FROM pg_database"));
        return listed.OutputText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
    }

    /// <summary>The arguments that run a program of PostgreSQL inside the database server's container.</summary>
    public static string[] Exec(params string[] program) => ["exec", "-T", "db", .. program];
}
