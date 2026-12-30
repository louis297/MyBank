using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// The steps <c>start</c> and <c>restore</c> share (LG1 R22 to R25): the database server, Fineract, the credential.
/// Each step that changes something writes a line to the output as soon as it is done (LG1 R19).
/// </summary>
public sealed class LegacyBank
{
    /// <summary>The database in which Fineract keeps the bank.</summary>
    public const string BankDatabase = "fineract_default";

    public static readonly string[] DatabaseNames = ["fineract_tenants", BankDatabase];

    /// <summary>The role that owns both databases.</summary>
    public const string Role = "fineract";
    private const string ApiUser = "mifos";

    /// <summary>The password Fineract's image gives every user, which everyone knows.</summary>
    private const string ImagePassword = "password";

    private static readonly TimeSpan ReadyInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ReadyLimit = TimeSpan.FromSeconds(600);

    private readonly ToolingContext _context;

    public LegacyBank(ToolingContext context)
    {
        _context = context;
        Store = new PasswordStore(context.StorePath, context.Random);
    }

    public PasswordStore Store { get; }

    /// <summary>How many things were changed.</summary>
    public int Changes { get; private set; }

    /// <summary>
    /// What Compose is handed for the database password when the store has none (R20). The compose file refuses
    /// an empty value. Only a verb that makes the passwords first (R23) starts a container.
    /// </summary>
    private const string NoPassword = "not-used-without-a-password-store";

    /// <summary>Compose with the store's database password. Makes no password.</summary>
    public Compose Compose =>
        new(_context.Docker, _context.LegacyFolder, Store.Find(PasswordName.Database) ?? NoPassword);

    /// <summary>Makes the passwords the store lacks (R12, R23).</summary>
    public void MakePasswords()
    {
        foreach (var name in Enum.GetValues<PasswordName>())
        {
            if (Store.Find(name) is null)
            {
                Store.Get(name);
                Changed($"Made the {name.ToString().ToLowerInvariant()} password and wrote it to {Store.Path}.");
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
            Changed($"Created the empty database {name}.");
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

    /// <summary>
    /// R25: signs in as mifos with the store's api password. When Fineract refuses it and accepts the image's
    /// credential, the image's passwords are replaced: every other user gets a password made at random and kept
    /// nowhere, then mifos gets the store's, and a sign-in shows that it holds.
    /// </summary>
    public async Task EnsureCredential()
    {
        var api = Store.Get(PasswordName.Api);
        if (await SignsIn(api))
        {
            return;
        }

        if (!await SignsIn(ImagePassword))
        {
            throw new ToolingException(
                "Fineract refused both the password store's api password and the image's. Its data were made with another " +
                "password store. remove and then start give a Fineract the store fits.");
        }

        var image = Client(ImagePassword);
        var users = Answered(await image.Send(HttpMethod.Get, "/users"), "Listing Fineract's users").Body;
        var mifosId = (int?)null;
        var kept = new HashSet<string>(StringComparer.Ordinal) { api, Store.Get(PasswordName.Database) };
        foreach (var user in users.EnumerateArray())
        {
            var id = user.GetProperty("id").GetInt32();
            var name = user.GetProperty("username").GetString();
            if (name == ApiUser)
            {
                mifosId = id;
                continue;
            }

            string password;
            do
            {
                password = PasswordMaker.Make(_context.Random);
            }
            while (!kept.Add(password));

            await SetPassword(image, id, password, $"Giving the user {name} a new password");
            Changed($"Gave Fineract's user {name} a password made at random and kept nowhere.");
        }

        if (mifosId is not { } mifos)
        {
            throw new ToolingException($"Fineract lists no user {ApiUser}.");
        }

        await SetPassword(image, mifos, api, $"Giving the user {ApiUser} the store's api password");
        if (!await SignsIn(api))
        {
            throw new ToolingException($"Fineract refused the store's api password after it was given to {ApiUser}.");
        }

        Changed($"Gave Fineract's user {ApiUser} the password store's api password.");
    }

    private void Changed(string line)
    {
        _context.Output.WriteLine(line);
        Changes++;
    }

    /// <summary>A client of Fineract's API as mifos with the given password.</summary>
    public FineractClient Client(string password) =>
        new(_context.Network, _context.Time, FineractAddress.Api, FineractAddress.Tenant, ApiUser, password);

    private async Task<bool> SignsIn(string password)
    {
        var body = new JsonObject { ["username"] = ApiUser, ["password"] = password };
        try
        {
            // The answer's body is not kept: it holds the credential.
            Answered(await Client(password).Send(HttpMethod.Post, "/authentication", body, holdsPassword: true), "Signing in");
            return true;
        }
        catch (FineractFailure failure) when (failure.Kind == FailureKind.CredentialRefused)
        {
            return false;
        }
    }

    private static async Task SetPassword(FineractClient client, int id, string password, string what)
    {
        var body = new JsonObject { ["password"] = password, ["repeatPassword"] = password };
        Answered(await client.Send(HttpMethod.Put, $"/users/{id}", body, holdsPassword: true), what);
    }

    private static Answer Answered(FineractResult result, string what) => result switch
    {
        Answer answer => answer,
        Refusal refusal => throw new ToolingException($"{what}: {refusal}"),
        _ => throw new InvalidOperationException(),
    };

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
