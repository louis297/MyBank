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
        var logins = Logins.Real;
        return RunAsync([.. connectionStrings], [("Core", logins.Core), ("Channels", logins.Channels), ("Payments", logins.Payments)], scripts, cancellationToken);
    }

    /// <summary>The check over these module connection strings, each with the login that it must name.</summary>
    private static async Task<StartupCheckOutcome> RunAsync(
        IReadOnlyList<KeyValuePair<string, string?>> connectionStrings,
        IReadOnlyList<(string Name, string Login)> expected,
        ScriptSet scripts,
        CancellationToken cancellationToken)
    {
        var configurationProblems = ConfigurationProblems(connectionStrings, expected, out var modules);
        if (configurationProblems.Count > 0)
        {
            return new StartupCheckOutcome(StartupCheckResult.ConfigurationWrong, configurationProblems);
        }

        var orderProblems = scripts.OrderProblems();
        if (orderProblems.Count > 0)
        {
            return new StartupCheckOutcome(
                StartupCheckResult.Refused,
                [.. orderProblems.Select(problem => $"the script set is not in order: {problem}")]);
        }

        // Every difference once, in the order it was first seen, however many logins saw it (SK3 R4).
        var problems = new List<string>();
        void Add(string problem)
        {
            if (!problems.Contains(problem, StringComparer.Ordinal))
            {
                problems.Add(problem);
            }
        }

        foreach (var module in modules)
        {
            IReadOnlyList<JournalRow> journal;
            try
            {
                journal = await ReadJournal(module, cancellationToken);
            }
            catch (SqlException error)
            {
                Add(Scrub(
                    $"{module.Login} could not read the schema journal: SQL Server error {error.Number}: {error.Message}",
                    modules));
                continue;
            }

            foreach (var difference in Differences(scripts, journal))
            {
                Add(difference);
            }
        }

        return problems.Count == 0
            ? new StartupCheckOutcome(StartupCheckResult.Passed, [])
            : new StartupCheckOutcome(StartupCheckResult.Refused, problems);
    }

    /// <summary>
    /// The same for a command that composes the module <c>core</c> and no other, which has one module connection string (MG5 R4).
    /// </summary>
    public static Task<StartupCheckOutcome> RunAsCoreAsync(string? connectionString, ScriptSet scripts, CancellationToken cancellationToken = default) =>
        RunAsync([KeyValuePair.Create("Core", connectionString)], [("Core", Logins.Real.Core)], scripts, cancellationToken);

    /// <summary>SK3 R3: every row of the journal, read as one module login.</summary>
    private static async Task<IReadOnlyList<JournalRow>> ReadJournal(ModuleConnection module, CancellationToken cancellationToken)
    {
        await using var connection = await SqlServer.Open(module.ConnectionString, database: null, cancellationToken);
        await using var command = SqlServer.Command(connection, "SELECT Number, Name, Hash FROM dbo.SchemaJournal ORDER BY Number");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<JournalRow>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new JournalRow(reader.GetInt32(0), reader.GetString(1), (byte[])reader.GetValue(2)));
        }

        return rows;
    }

    /// <summary>
    /// SK3 R4: the journal names exactly the scripts of the set, one row for each with the same number, file name
    /// and hash, and no other row. One line for each thing that differs.
    /// </summary>
    private static IEnumerable<string> Differences(ScriptSet scripts, IReadOnlyList<JournalRow> journal)
    {
        var rows = journal.ToDictionary(row => row.Number);
        foreach (var script in scripts.OrderBy(script => script.Number))
        {
            var number = script.Number!.Value;
            if (!rows.TryGetValue(number, out var row))
            {
                yield return $"{script.FileName} is a script of this build, and the schema journal has no row for it";
                continue;
            }

            if (!string.Equals(row.Name, script.FileName, StringComparison.Ordinal))
            {
                yield return $"script {number}: the schema journal holds the name {row.Name}, this build holds {script.FileName}";
            }

            if (!row.Hash.AsSpan().SequenceEqual(script.Hash))
            {
                yield return $"{script.FileName}: the schema journal holds the hash {Convert.ToHexString(row.Hash)}, this build holds {Convert.ToHexString(script.Hash)}";
            }
        }

        var numbers = scripts.Select(script => script.Number!.Value).ToHashSet();
        foreach (var row in journal.Where(row => !numbers.Contains(row.Number)))
        {
            yield return $"the schema journal holds {row.Name}, numbered {row.Number}, and this build has no script of that number";
        }
    }

    /// <summary>A message with every password and connection string of the module connection strings taken out (SK3 R5).</summary>
    private static string Scrub(string message, IReadOnlyList<ModuleConnection> modules) =>
        modules
            .SelectMany(module => new[] { module.ConnectionString, module.Password })
            .Where(secret => secret.Length > 0)
            .OrderByDescending(secret => secret.Length)
            .Aggregate(message, (text, secret) => text.Replace(secret, "***", StringComparison.Ordinal));

    private sealed record JournalRow(int Number, string Name, byte[] Hash);

    /// <summary>
    /// SK3 R2: every problem with the connection strings, found without connecting. Gives back the module
    /// connection strings that are expected, read, with their logins.
    /// </summary>
    private static List<string> ConfigurationProblems(
        IReadOnlyList<KeyValuePair<string, string?>> given,
        IReadOnlyList<(string Name, string Login)> expected,
        out IReadOnlyList<ModuleConnection> modules)
    {
        var problems = new List<string>();
        var read = new List<ModuleConnection>();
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
