using Microsoft.Data.SqlClient;
using MyBank.SchemaApplicator;

namespace MyBank.Testing;

/// <summary>
/// The template database of one run (SK2 R26): provisioned, and built by the schema applicator with the carried set, once. Only its
/// backup is kept, on the server, and test databases are restored from that. Restoring takes a fraction of the time, above all
/// when many are asked for at once: provisioning runs on one server wait for each other, and restores do not. Any other test database is
/// backed up and restored under another name in the same way (CO2 R26).
/// </summary>
internal sealed class TestTemplate
{
    private const int LimitSeconds = 120;

    private readonly TestServer _server;
    private readonly string _name;
    private readonly string _folder;

    /// <summary>The name that the files of the database have in it, which a restore under another name does not change.</summary>
    private readonly string _files;

    private TestTemplate(TestServer server, string name, string folder, string files)
    {
        _server = server;
        _name = name;
        _folder = folder;
        _files = files;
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

            return await BackUp(server, name);
        }
        finally
        {
            await TestDatabases.DropIfExists(server, name);
        }
    }

    /// <summary>Backs a database of the server up as it is now. The backup is deleted by <see cref="DeleteBackup"/>.</summary>
    public static async Task<TestTemplate> BackUp(TestServer server, string name)
    {
        await using var connection = await Open(server);
        await using var files = new SqlCommand("SELECT name FROM sys.master_files WHERE database_id = DB_ID(@name) AND type_desc = 'ROWS'", connection);
        files.Parameters.AddWithValue("@name", name);
        var backup = new TestTemplate(server, name, await DataFolder(connection), (string)(await files.ExecuteScalarAsync())!);
        await Execute(connection, "BACKUP DATABASE @name TO DISK = @backup WITH COPY_ONLY, COMPRESSION", ("@name", name), ("@backup", backup.Backup));
        return backup;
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
            ("@data", _files),
            ("@dataFile", $"{_folder}{name}.mdf"),
            ("@log", $"{_files}_log"),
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
