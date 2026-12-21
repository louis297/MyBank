using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace MyBank.Platform;

/// <summary>
/// How a module makes its <see cref="DbContext"/> (ADR 0002 points 22 to 24 and 42, CH2 R6): from its module
/// connection string, with the SQL Server provider, no lazy loading and no retrying of EF Core's own, and a lock
/// time-out set on every connection each time it is opened.
/// </summary>
public static class ModuleDatabase
{
    /// <summary>The lock time-out of every connection, unless a test gives another.</summary>
    public static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(5);

    /// <summary>The options of a module's context over its module connection string.</summary>
    public static DbContextOptions<TContext> Options<TContext>(string connectionString, TimeSpan? lockTimeout = null)
        where TContext : DbContext =>
        Build<TContext>(builder => builder.UseSqlServer(connectionString), lockTimeout);

    /// <summary>
    /// The options of a module's context over a connection that the caller holds. The caller opens it through
    /// <see cref="LockTimeoutInterceptor"/>'s rule: a connection the context opens itself gets the time-out then.
    /// </summary>
    public static DbContextOptions<TContext> Options<TContext>(DbConnection connection, TimeSpan? lockTimeout = null)
        where TContext : DbContext =>
        Build<TContext>(builder => builder.UseSqlServer(connection), lockTimeout);

    private static DbContextOptions<TContext> Build<TContext>(Action<DbContextOptionsBuilder<TContext>> provider, TimeSpan? lockTimeout)
        where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>();
        provider(builder);
        builder.AddInterceptors(new LockTimeoutInterceptor(lockTimeout ?? LockTimeout), AmountCheck.Instance);
        return builder.Options;
    }
}
