namespace MyBank.Legacy.Tooling;

/// <summary>
/// The steps <c>start</c> and <c>restore</c> share (LG1 R22 to R25): the database server, Fineract, the credential.
/// Each step that changes something adds a line to <see cref="Changes"/>.
/// </summary>
public sealed class LegacyBank
{
    public static readonly string[] DatabaseNames = ["fineract_tenants", "fineract_default"];

    private const string Role = "fineract";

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
