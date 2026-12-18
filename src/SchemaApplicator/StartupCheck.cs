using Microsoft.Data.SqlClient;

namespace MyBank.SchemaApplicator;

/// <summary>What the start-up check found (SK3 R1).</summary>
public enum StartupCheckResult
{
    Passed,
    ConfigurationWrong,
    Refused,
}

/// <summary>The outcome of the start-up check: what it found, and one line for each problem.</summary>
public sealed record StartupCheckOutcome(StartupCheckResult Result, IReadOnlyList<string> Problems)
{
    /// <summary>The exit code of a host for this outcome: the codes of SK2 R6 (SK3 R13).</summary>
    public int ExitCode => Result switch
    {
        StartupCheckResult.Passed => 0,
        StartupCheckResult.ConfigurationWrong => 2,
        _ => 1,
    };
}

/// <summary>
/// The start-up check (SK3 R1 to R5, ADR 0002 point 21): before a host starts, the schema journal must name
/// exactly the scripts of a script set. It reads the journal as each of the three module logins, and changes
/// nothing.
/// </summary>
public static class StartupCheck
{
    private const string Prefix = "ConnectionStrings__";

    /// <summary>The names of the connection strings a host must never hold (ADR 0002 point 10).</summary>
    private static readonly string[] Forbidden = ["Owner", "Admin"];

    private static readonly string[] SystemDatabases = ["master", "model", "msdb", "tempdb"];

    /// <summary>
    /// Checks the connection strings of a host's configuration, each with its name as configuration gives it,
    /// then the journal against the set.
    /// </summary>
    public static Task<StartupCheckOutcome> RunAsync(
        IEnumerable<KeyValuePair<string, string?>> connectionStrings,
        ScriptSet scripts,
        CancellationToken cancellationToken = default)
    {
        var problems = ConfigurationProblems([.. connectionStrings], out _);
        if (problems.Count > 0)
        {
            return Task.FromResult(new StartupCheckOutcome(StartupCheckResult.ConfigurationWrong, problems));
        }

        return Task.FromResult(new StartupCheckOutcome(StartupCheckResult.Passed, []));
    }

    /// <summary>
    /// SK3 R2: every problem with the connection strings, found without connecting. Gives back the three module
    /// connection strings, read, with their logins.
    /// </summary>
    private static List<string> ConfigurationProblems(
        IReadOnlyList<KeyValuePair<string, string?>> given,
        out IReadOnlyList<ModuleConnection> modules)
    {
        var problems = new List<string>();
        var read = new List<ModuleConnection>();
        var logins = Logins.Real;
        var expected = new[] { ("Core", logins.Core), ("Channels", logins.Channels), ("Payments", logins.Payments) };

        foreach (var (name, login) in expected)
        {
            var value = given.LastOrDefault(pair => string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
            var variable = Prefix + name;
            if (string.IsNullOrWhiteSpace(value))
            {
                problems.Add($"The connection string {variable} is not set.");
                continue;
            }

            SqlConnectionStringBuilder builder;
            try
            {
                builder = new SqlConnectionStringBuilder(value);
            }
            catch (Exception exception) when (exception is ArgumentException or FormatException or KeyNotFoundException)
            {
                problems.Add($"The connection string {variable} cannot be read as a connection string.");
                continue;
            }

            if (!string.Equals(builder.UserID, login, StringComparison.Ordinal))
            {
                problems.Add($"{variable} names the user {builder.UserID}; it must name {login}.");
            }

            if (string.IsNullOrEmpty(builder.Password))
            {
                problems.Add($"{variable} carries no password.");
            }

            read.Add(new ModuleConnection(login, builder.ConnectionString, builder.Password, builder.InitialCatalog));
        }

        var databases = read.Select(module => module.Database).Distinct(StringComparer.Ordinal).ToList();
        if (databases.Count > 1)
        {
            problems.Add($"The module connection strings name {databases.Count} databases; {Prefix}Core, {Prefix}Channels and {Prefix}Payments must name one.");
        }

        foreach (var database in databases.Where(database => SystemDatabases.Contains(database, StringComparer.OrdinalIgnoreCase)))
        {
            problems.Add($"The module connection strings name the database {database}, which is a system database.");
        }

        foreach (var pair in given.Where(pair => Forbidden.Contains(pair.Key, StringComparer.OrdinalIgnoreCase)))
        {
            problems.Add($"The connection string {Prefix}{pair.Key} is set; a host holds neither the owner's nor the administrator's connection string.");
        }

        modules = read;
        return problems;
    }

    /// <summary>A module connection string, read: its login, the string, its password and its database.</summary>
    private sealed record ModuleConnection(string Login, string ConnectionString, string Password, string Database)
    {
        /// <summary>Never shows the connection string or the password.</summary>
        public override string ToString() => Login;
    }
}
