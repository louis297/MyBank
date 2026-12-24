using Microsoft.Data.SqlClient;
using MyBank.SchemaApplicator;

namespace MyBank.Testing;

/// <summary>
/// The template database of one run (SK2 R26): provisioned, and built by the schema applicator with the carried set, once. Only its
/// backup is kept, on the server, and test databases are restored from that. Restoring takes a fraction of the time, above all
/// when many are asked for at once: provisioning runs on one server wait for each other, and restores do not.
/// </summary>
internal sealed class TestTemplate
{
    private const int LimitSeconds = 120;

    private readonly TestServer _server;
    private readonly string _name;
    private readonly string _folder;

    private TestTemplate(TestServer server, string name, string folder)
    {
        _server = server;
        _name = name;
        _folder = folder;
    }

    /// <summary>The backup's file on the server.</summary>
    public string Backup => $"{_folder}{_name}.bak";

    /// <summary>Provisions and builds the template on a server, backs it up, and drops it.</summary>
    /// <param name="server">The server.</param>
    /// <param name="name">A name that no database on the server has.</param>
    public static async Task<TestTemplate> Make(TestServer server, string name)
    {
        var (logins, passwords) = (Logins.Real, server.LoginPasswords);
        try
        {
            await Provisioning.RunAsync(server.AdministratorConnectionString, name, logins, passwords);
            await Applying.RunAsync(server.ConnectionStringFor(logins.Owner, passwords.Owner, name), ScriptSet.Carried, logins, TimeProvider.System);

            await using var connection = await Open(server);
            var template = new TestTemplate(server, name, await DataFolder(connection));
            await Execute(connection, "BACKUP DATABASE @name TO DISK = @backup WITH COPY_ONLY, COMPRESSION", ("@name", name), ("@backup", template.Backup));
            return template;
        }
        finally
        {
            await TestDatabases.DropIfExists(server, name);
        }
    }

    /// <summary>Makes a database that is a copy of the template, owned by the owner login: a restored database is its restorer's.</summary>
    public async Task RestoreAs(string name)
    {
        await using var connection = await Open(_server);
        await Execute(
            connection,
            "RESTORE DATABASE @name FROM DISK = @backup WITH MOVE @data TO @dataFile, MOVE @log TO @logFile",
            ("@name", name),
            ("@backup", Backup),
            ("@data", _name),
            ("@dataFile", $"{_folder}{name}.mdf"),
            ("@log", $"{_name}_log"),
            ("@logFile", $"{_folder}{name}_log.ldf"));
        await Execute(connection, $"ALTER AUTHORIZATION ON DATABASE::[{name}] TO [{Logins.Real.Owner}]");
    }

    /// <summary>Deletes the backup from the server.</summary>
    public async Task DeleteBackup()
    {
        await using var connection = await Open(_server);
        await Execute(connection, "EXEC master.sys.xp_delete_files @backup", ("@backup", Backup));
    }

    private static async Task<SqlConnection> Open(TestServer server)
    {
        var connection = new SqlConnection(server.AdministratorConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>The folder in which the server keeps its databases, with the separator at its end.</summary>
    private static async Task<string> DataFolder(SqlConnection connection)
    {
        await using var command = new SqlCommand("SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(260))", connection);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    private static async Task Execute(SqlConnection connection, string statement, params (string Name, string Value)[] parameters)
    {
        await using var command = new SqlCommand(statement, connection) { CommandTimeout = LimitSeconds };
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }
}
