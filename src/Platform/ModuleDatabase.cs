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
        where TContext : DbContext => throw new NotImplementedException();

    /// <summary>The options of a module's context over a connection that the caller holds.</summary>
    public static DbContextOptions<TContext> Options<TContext>(DbConnection connection, TimeSpan? lockTimeout = null)
        where TContext : DbContext => throw new NotImplementedException();
}
