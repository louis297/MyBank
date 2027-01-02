using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using MyBank.Primitives;
using MyBank.SchemaApplicator;

namespace MyBank.Testing;

/// <summary>
/// The test databases of one run on one test server (SK2 R26 and R27): one shared database, made when it is
/// first asked for, with the first business date of CL1 R30 and the ledger currencies of CL3 R27, and fresh ones that a
/// test asks for. All but the empty ones are copies of one template, made when the first is asked for. Disposing drops every database it
/// made that still exists, and deletes the backup of the template.
/// </summary>
public sealed class TestDatabases(TestServer server) : IAsyncDisposable
{
    public const string NamePrefix = "MyBankTest_";

    private readonly SemaphoreSlim _sharedGate = new(1, 1);
    private readonly SemaphoreSlim _templateGate = new(1, 1);
    private readonly Lock _madeGate = new();
    private readonly List<TestDatabase> _made = [];
    private TestDatabase? _shared;
    private TestTemplate? _template;

    public TestServer Server { get; } = server;

    /// <summary>The file on the server that holds the backup of this run's template database, or null while there is none.</summary>
    public string? TemplateBackup => _template?.Backup;

    /// <summary>The run's shared test database, the same every time it is asked for.</summary>
    public async Task<TestDatabase> Shared()
    {
        await _sharedGate.WaitAsync();
        try
        {
            return _shared ??= await Make(empty: false, FirstBusinessDate.Shared, LedgerFixtures.SharedCurrencies, isShared: true, release: _ => ValueTask.CompletedTask);
        }
        finally
        {
            _sharedGate.Release();
        }
    }

    /// <summary>A database of the test's own, dropped when the test lets it go.</summary>
    /// <param name="empty">Whether no script is applied to it.</param>
    /// <param name="first">The first business date that the ledger is to have, or none (CL1 R30).</param>
    /// <param name="currencies">The currencies that the ledger is to keep its books in, or none (CL3 R27).</param>
    public Task<TestDatabase> Fresh(bool empty = false, FirstBusinessDate? first = null, IReadOnlyList<Currency>? currencies = null) =>
        empty && first is not null
            ? throw new ArgumentException("A database with no table has no first business date.", nameof(first))
            : first is null && currencies is { Count: > 0 }
                ? throw new ArgumentException("A core with no first business date keeps no currency.", nameof(currencies))
                : Make(empty, first, currencies ?? [], isShared: false, release: Drop);

    /// <summary>
    /// A database that is a restore of a backup of another, taken now: what a bank's database is that has reached another server (CO2 R24 and R26). It is dropped when
    /// the test lets it go.
    /// </summary>
    public async Task<TestDatabase> RestoredCopy(TestDatabase database)
    {
        var backup = await TestTemplate.BackUp(Server, database.Name);
        try
        {
            var copy = Named(NewName(), isShared: false, Drop);
            await backup.RestoreAs(copy.Name);
            return copy;
        }
        finally
        {
            await backup.DeleteBackup();
        }
    }

    /// <summary>Drops every database this run made that still exists, and deletes the backup of its template.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_template is { } template)
        {
            _template = null;
            await template.DeleteBackup();
        }

        List<TestDatabase> made;
        lock (_madeGate)
        {
            made = [.. _made];
            _made.Clear();
        }

        foreach (var database in made)
        {
            await DropIfExists(database);
        }

        _shared = null;
    }

    private async Task<TestDatabase> Make(bool empty, FirstBusinessDate? first, IReadOnlyList<Currency> currencies, bool isShared, Func<TestDatabase, ValueTask> release)
    {
        var database = Named(NewName(), isShared, release);
        if (empty)
        {
            await Provisioning.RunAsync(Server.AdministratorConnectionString, database.Name, Logins.Real, Server.LoginPasswords);
        }
        else
        {
            await (await Template()).RestoreAs(database.Name);
        }

        if (first is not null)
        {
            await first.SetOn(database);
            foreach (var currency in currencies)
            {
                await database.KeepCurrency(currency, first.Clock);
            }
        }

        return database;
    }

    /// <summary>The test database of a name, which the server has not made yet. Disposing the run drops it.</summary>
    private TestDatabase Named(string name, bool isShared, Func<TestDatabase, ValueTask> release)
    {
        var (logins, passwords) = (Logins.Real, Server.LoginPasswords);
        var database = new TestDatabase(
            name,
            Server.ConnectionStringFor(logins.Owner, passwords.Owner, name),
            Server.ConnectionStringFor(logins.Core, passwords.Core, name),
            Server.ConnectionStringFor(logins.Channels, passwords.Channels, name),
            Server.ConnectionStringFor(logins.Payments, passwords.Payments, name),
            isShared,
            release);
        lock (_madeGate)
        {
            _made.Add(database);
        }

        return database;
    }

    /// <summary>This run's template, made when it is first asked for. One that could not be made is tried again by the next to ask.</summary>
    private async Task<TestTemplate> Template()
    {
        await _templateGate.WaitAsync();
        try
        {
            return _template ??= await TestTemplate.Make(Server, NewName());
        }
        finally
        {
            _templateGate.Release();
        }
    }

    private static string NewName() => NamePrefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();

    private async ValueTask Drop(TestDatabase database)
    {
        lock (_madeGate)
        {
            _made.Remove(database);
        }

        await DropIfExists(database);
    }

    private async Task DropIfExists(TestDatabase database)
    {
        foreach (var connectionString in new[] { database.Owner, database.Core, database.Channels, database.Payments })
        {
            using var pooled = new SqlConnection(connectionString);
            SqlConnection.ClearPool(pooled);
        }

        await DropIfExists(Server, database.Name);
    }

    /// <summary>Drops the database of a name, if the server has one.</summary>
    internal static async Task DropIfExists(TestServer server, string name)
    {
        await using var connection = new SqlConnection(server.AdministratorConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            IF DB_ID(@name) IS NOT NULL
            BEGIN
                DECLARE @drop nvarchar(max) =
                    N'ALTER DATABASE ' + QUOTENAME(@name) + N' SET SINGLE_USER WITH ROLLBACK IMMEDIATE; ' +
                    N'DROP DATABASE ' + QUOTENAME(@name) + N';';
                EXEC sys.sp_executesql @drop;
            END
            """, connection);
        command.Parameters.AddWithValue("@name", name);
        await command.ExecuteNonQueryAsync();
    }
}
