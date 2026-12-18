using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using MyBank.Testing;

namespace MyBank.SchemaApplicator.Tests.Support;

/// <summary>
/// A database and four logins with names of a test's own (SK2, Test list), so that a test of provisioning,
/// applying or reset never touches the real logins. Disposing drops whatever exists under those names.
/// </summary>
public sealed class OwnNames : IAsyncDisposable
{
    private OwnNames(string administrator, string suffix)
    {
        Administrator = administrator;
        Suffix = suffix;
        Database = $"MyBankTest_{suffix}";
        var prefix = $"mybanktest_{suffix}";
        Logins = new Logins($"{prefix}_owner", $"{prefix}_core", $"{prefix}_channels", $"{prefix}_payments");
        Passwords = new LoginPasswords(NewPassword(), NewPassword(), NewPassword(), NewPassword());
    }

    /// <summary>The administrator's connection string, to master.</summary>
    public string Administrator { get; }

    public string Suffix { get; }

    public string Database { get; }

    public Logins Logins { get; }

    public LoginPasswords Passwords { get; }

    public string Owner => Sql.As(Administrator, Logins.Owner, Passwords.Owner, Database);

    public string Core => Sql.As(Administrator, Logins.Core, Passwords.Core, Database);

    public string Channels => Sql.As(Administrator, Logins.Channels, Passwords.Channels, Database);

    public string Payments => Sql.As(Administrator, Logins.Payments, Passwords.Payments, Database);

    /// <summary>The administrator's connection string, to the test's database.</summary>
    public string AdministratorInDatabase => Sql.To(Administrator, Database);

    public static async Task<OwnNames> Make()
    {
        var server = await TestRun.Server();
        return new OwnNames(server.AdministratorConnectionString, Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant());
    }

    /// <summary>A password that SQL Server's policy accepts, with a single quote and a closing bracket in it.</summary>
    public static string NewPassword() =>
        "Pw'1]" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();

    public Task<Report> Provision() => Provisioning.RunAsync(Administrator, Database, Logins, Passwords);

    /// <summary>Applies a set as the owner login, with a clock of the test's own.</summary>
    public Task<Report> Apply(ScriptSet scripts, TimeProvider? time = null, TimeSpan? lockLimit = null) =>
        Applying.RunAsync(Owner, scripts, Logins, time ?? FixedTime.Example, lockLimit);

    /// <summary>
    /// Creates, as the owner login, the four roles that the first script creates (R19). A test that applies a
    /// set without the first script calls this first, so that applying has roles for the module logins (R17).
    /// </summary>
    public Task CreateRoles() => Sql.Execute(Owner, """
        CREATE ROLE core_module;
        CREATE ROLE channels_module;
        CREATE ROLE payments_module;
        CREATE ROLE schema_journal_reader;
        """);

    /// <summary>Resets the test's database, building it with the full set.</summary>
    public Task<Report> Reset() =>
        SchemaApplicator.Reset.RunAsync(Administrator, Owner, Logins, Passwords, Scripts.FullSet(), FixedTime.Example);

    /// <summary>The test's four logins, each with its security id and when it was made and last changed.</summary>
    public Task<IReadOnlyList<string>> LoginsOnTheServer() => Sql.Rows(Administrator, $"""
        SELECT name, sid, create_date, modify_date FROM sys.server_principals
        WHERE name LIKE 'mybanktest[_]{Suffix}[_]%' ORDER BY name
        """);

    /// <summary>Provisions, and applies the full set.</summary>
    public async Task<Report> ProvisionAndApplyTheFullSet()
    {
        await Provision();
        return await Apply(Scripts.FullSet());
    }

    /// <summary>Provisions, and creates the four roles: where every test of applying the small set starts.</summary>
    public async Task ProvisionForTheSmallSet()
    {
        await Provision();
        await CreateRoles();
    }

    public async ValueTask DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        await Sql.Execute(Administrator, """
            IF DB_ID(@database) IS NOT NULL
            BEGIN
                DECLARE @drop nvarchar(max) =
                    N'ALTER DATABASE ' + QUOTENAME(@database) + N' SET SINGLE_USER WITH ROLLBACK IMMEDIATE; ' +
                    N'DROP DATABASE ' + QUOTENAME(@database) + N';';
                EXEC sys.sp_executesql @drop;
            END
            """, ("@database", Database));

        foreach (var login in Logins.All)
        {
            await Sql.Execute(Administrator, """
                DECLARE @kill nvarchar(max) = N'';
                SELECT @kill += N'KILL ' + CAST(session_id AS nvarchar(10)) + N'; '
                FROM sys.dm_exec_sessions WHERE login_name = @login AND session_id <> @@SPID;
                EXEC sys.sp_executesql @kill;
                IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = @login)
                BEGIN
                    DECLARE @drop nvarchar(max) = N'DROP LOGIN ' + QUOTENAME(@login) + N';';
                    EXEC sys.sp_executesql @drop;
                END
                """, ("@login", login));
        }
    }
}
