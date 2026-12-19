using Microsoft.Data.SqlClient;

namespace MyBank.SchemaApplicator;

/// <summary>
/// The command (SK2 R4 to R6): one verb, provision, apply or reset, with its configuration in five environment
/// variables. It works on the carried set, under the real names of the four logins.
/// </summary>
public static class Program
{
    private const int Done = 0;
    private const int Refused = 1;
    private const int Wrong = 2;

    private const string Admin = "ConnectionStrings__Admin";
    private const string Owner = "ConnectionStrings__Owner";
    private const string Core = "ConnectionStrings__Core";
    private const string Channels = "ConnectionStrings__Channels";
    private const string Payments = "ConnectionStrings__Payments";

    private static readonly string[] SystemDatabases = ["master", "model", "msdb", "tempdb"];

    public static async Task<int> Main(string[] args)
    {
        var environment = Environment.GetEnvironmentVariables()
            .Cast<System.Collections.DictionaryEntry>()
            .ToDictionary(entry => (string)entry.Key, entry => (string?)entry.Value, StringComparer.Ordinal);
        return await Run(args, environment, Console.Out, Console.Error);
    }

    /// <summary>Runs the command with the given arguments and environment, writing to the given writers.</summary>
    internal static async Task<int> Run(
        IReadOnlyList<string> args,
        IReadOnlyDictionary<string, string?> environment,
        TextWriter output,
        TextWriter error)
    {
        if (args.Count != 1 || args[0] is not ("provision" or "apply" or "reset"))
        {
            await error.WriteLineAsync("Give one verb: provision, apply or reset.");
            return Wrong;
        }

        var verb = args[0];
        var configuration = Read(verb, environment, out var problems);
        if (configuration is null)
        {
            foreach (var problem in problems)
            {
                await error.WriteLineAsync(problem);
            }

            return Wrong;
        }

        try
        {
            var report = verb switch
            {
                "provision" => await Provisioning.RunAsync(
                    configuration.Admin!, configuration.Database, Logins.Real, configuration.Passwords!),
                "apply" => await Applying.RunAsync(
                    configuration.Owner, ScriptSet.Carried, Logins.Real, TimeProvider.System),
                _ => await Reset.RunAsync(
                    configuration.Admin!, configuration.Owner, Logins.Real, configuration.Passwords!, ScriptSet.Carried, TimeProvider.System),
            };

            if (report.Count == 0)
            {
                await output.WriteLineAsync("nothing was changed");
            }

            foreach (var entry in report)
            {
                await output.WriteLineAsync(entry);
            }

            return Done;
        }
        catch (SchemaApplicatorException failure)
        {
            await error.WriteLineAsync($"{verb} stopped:");
            foreach (var problem in failure.Problems)
            {
                await error.WriteLineAsync(configuration.Scrub(problem));
            }

            return Refused;
        }
        catch (SqlException failure)
        {
            await error.WriteLineAsync(configuration.Scrub($"{verb} failed with SQL Server error {failure.Number}: {failure.Message}"));
            return Refused;
        }
        catch (Exception failure)
        {
            await error.WriteLineAsync(configuration.Scrub($"{verb} failed: {failure.Message}"));
            return Refused;
        }
    }

    /// <summary>Reads and checks the configuration a verb needs (SK2 R4 and R5), before anything connects.</summary>
    private static Configuration? Read(string verb, IReadOnlyDictionary<string, string?> environment, out List<string> problems)
    {
        problems = [];
        var needed = verb == "apply" ? new[] { Owner } : [Admin, Owner, Core, Channels, Payments];
        var values = new Dictionary<string, SqlConnectionStringBuilder>(StringComparer.Ordinal);

        foreach (var name in needed)
        {
            if (!environment.TryGetValue(name, out var value) || string.IsNullOrWhiteSpace(value))
            {
                problems.Add($"The environment variable {name} is not set.");
                continue;
            }

            try
            {
                values[name] = new SqlConnectionStringBuilder(value);
            }
            catch (Exception exception) when (exception is ArgumentException or FormatException or KeyNotFoundException)
            {
                problems.Add($"The environment variable {name} does not hold a connection string that can be read.");
            }
        }

        if (problems.Count > 0)
        {
            return null;
        }

        if (values.TryGetValue(Admin, out var admin) && string.IsNullOrWhiteSpace(admin.DataSource))
        {
            problems.Add($"{Admin} names no server.");
        }

        var logins = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Owner] = Logins.Real.Owner,
            [Core] = Logins.Real.Core,
            [Channels] = Logins.Real.Channels,
            [Payments] = Logins.Real.Payments,
        };
        foreach (var (name, login) in logins.Where(pair => values.ContainsKey(pair.Key)))
        {
            var value = values[name];
            if (!string.Equals(value.UserID, login, StringComparison.Ordinal))
            {
                problems.Add($"{name} names the user {value.UserID}; it must name {login}.");
            }

            if (string.IsNullOrEmpty(value.Password))
            {
                problems.Add($"{name} carries no password.");
            }
        }

        var databases = logins.Keys.Where(values.ContainsKey).Select(name => values[name].InitialCatalog).Distinct(StringComparer.Ordinal).ToList();
        if (databases.Count > 1)
        {
            problems.Add($"The connection strings name {databases.Count} databases; {Owner}, {Core}, {Channels} and {Payments} must name one.");
        }

        var database = values[Owner].InitialCatalog;
        if (string.IsNullOrWhiteSpace(database))
        {
            problems.Add($"{Owner} names no database.");
        }
        else if (SystemDatabases.Contains(database, StringComparer.OrdinalIgnoreCase))
        {
            problems.Add($"The connection strings name the database {database}, which is a system database.");
        }

        if (problems.Count > 0)
        {
            return null;
        }

        var passwords = verb == "apply"
            ? null
            : new LoginPasswords(values[Owner].Password, values[Core].Password, values[Channels].Password, values[Payments].Password);
        var secrets = needed
            .Select(name => environment[name]!)
            .Concat(values.Values.Select(value => value.Password))
            .Where(secret => secret.Length > 0)
            .OrderByDescending(secret => secret.Length)
            .ToList();
        return new Configuration(admin?.ConnectionString, values[Owner].ConnectionString, database, passwords, secrets);
    }

    private sealed record Configuration(string? Admin, string Owner, string Database, LoginPasswords? Passwords, IReadOnlyList<string> Secrets)
    {
        /// <summary>A message with every password and connection string of the configuration taken out (SK2 R6).</summary>
        public string Scrub(string message) =>
            Secrets.Aggregate(message, (text, secret) => text.Replace(secret, "***", StringComparison.Ordinal));
    }
}
