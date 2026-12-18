using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace MyBank.Testing;

/// <summary>
/// The SQL Server one test project's run uses (SK2 R23): the server named by <see cref="VariableName"/>, or a
/// container started with Testcontainers when the variable is not set or is empty.
/// </summary>
public sealed class TestServer : IAsyncDisposable
{
    public const string VariableName = "MYBANK_TEST_SQLSERVER";

    /// <summary>How long a run waits for its server to answer.</summary>
    public static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(120);

    private const string MemoryLimitMegabytes = "4096";

    private static readonly Lazy<string> Image = new(ReadImageName);

    private readonly MsSqlContainer? _container;

    private TestServer(string administratorConnectionString, MsSqlContainer? container)
    {
        AdministratorConnectionString = administratorConnectionString;
        _container = container;
    }

    /// <summary>The image that database/sqlserver-image names (SK2 R24).</summary>
    public static string ImageName => Image.Value;

    /// <summary>The administrator's connection string, to master.</summary>
    public string AdministratorConnectionString { get; }

    /// <summary>The id of the container this server started, or null when it came from the variable.</summary>
    public string? ContainerId => _container?.Id;

    /// <summary>
    /// A connection string that is the administrator's with the user, the password and the database replaced,
    /// and every other setting kept (SK2 R25).
    /// </summary>
    public string ConnectionStringFor(string user, string password, string database) =>
        new SqlConnectionStringBuilder(AdministratorConnectionString)
        {
            UserID = user,
            Password = password,
            InitialCatalog = database,
        }.ConnectionString;

    /// <summary>The passwords of the four logins on this server (SK2 R25).</summary>
    public SchemaApplicator.LoginPasswords LoginPasswords =>
        TestPasswords.For(new SqlConnectionStringBuilder(AdministratorConnectionString).Password);

    /// <summary>True when a run given this value of the variable starts a container of its own.</summary>
    public static bool StartsContainer(string? variableValue) => string.IsNullOrEmpty(variableValue);

    /// <summary>Gets the server for a value of the variable, and waits until it answers, for at most the limit.</summary>
    public static async Task<TestServer> StartAsync(string? variableValue, TimeSpan answerLimit)
    {
        var clock = Stopwatch.StartNew();
        if (!StartsContainer(variableValue))
        {
            var given = new TestServer(variableValue!, container: null);
            await WaitUntilAnswers(given.AdministratorConnectionString, answerLimit, clock);
            return given;
        }

        var container = new MsSqlBuilder(ImageName)
            .WithPassword(NewAdministratorPassword())
            .WithEnvironment("MSSQL_MEMORY_LIMIT_MB", MemoryLimitMegabytes)
            .Build();
        try
        {
            using var limit = new CancellationTokenSource(answerLimit);
            try
            {
                await container.StartAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                throw NoAnswer(answerLimit, "the container did not become ready");
            }

            var server = new TestServer(container.GetConnectionString(), container);
            await WaitUntilAnswers(server.AdministratorConnectionString, answerLimit, clock);
            return server;
        }
        catch
        {
            await container.DisposeAsync();
            throw;
        }
    }

    /// <summary>Removes the container this server started, if it started one.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    private static async Task WaitUntilAnswers(string connectionString, TimeSpan answerLimit, Stopwatch clock)
    {
        var probe = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" };
        var lastError = "no attempt was made";
        while (true)
        {
            var left = answerLimit - clock.Elapsed;
            if (left <= TimeSpan.Zero)
            {
                throw NoAnswer(answerLimit, lastError);
            }

            probe.ConnectTimeout = (int)Math.Clamp(Math.Ceiling(left.TotalSeconds), 1, 15);
            try
            {
                await using var connection = new SqlConnection(probe.ConnectionString);
                using var cancel = new CancellationTokenSource(left);
                await connection.OpenAsync(cancel.Token);
                await using var command = new SqlCommand("SELECT 1", connection);
                await command.ExecuteScalarAsync(cancel.Token);
                return;
            }
            catch (Exception error) when (error is SqlException or OperationCanceledException or InvalidOperationException)
            {
                lastError = error is SqlException sql ? $"SQL Server error {sql.Number}" : error.GetType().Name;
            }

            var pause = TimeSpan.FromMilliseconds(500);
            if (answerLimit - clock.Elapsed > pause)
            {
                await Task.Delay(pause);
            }
        }
    }

    private static TestServerException NoAnswer(TimeSpan answerLimit, string lastError) =>
        new($"The test server did not answer within {answerLimit.TotalSeconds:0} seconds ({lastError}).");

    /// <summary>A password SQL Server's policy accepts: upper and lower case letters, digits and a symbol.</summary>
    private static string NewAdministratorPassword() =>
        "Aa1!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    private static string ReadImageName()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("sqlserver-image")
            ?? throw new InvalidOperationException("Testing carries no sqlserver-image resource.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Trim();
    }
}
