using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MyBank.Platform;

/// <summary>
/// The contexts of one module over its module connection string (CH2 R6), and the running of a use case in one
/// transaction, again from its start when SQL Server ends it as the victim of a deadlock (1205) or a lock is not
/// granted in time (1222), at most three times in all (ADR 0002 point 42, CH2 R9).
/// </summary>
public sealed class ModuleContexts<TContext>
    where TContext : DbContext
{
    private readonly string _connectionString;
    private readonly Func<DbContextOptions<TContext>, TContext> _make;
    private readonly TimeSpan? _lockTimeout;
    private readonly DbConnection? _connection;

    public ModuleContexts(string connectionString, Func<DbContextOptions<TContext>, TContext> make, TimeSpan? lockTimeout = null)
        : this(connectionString, make, lockTimeout, connection: null)
    {
    }

    private ModuleContexts(string connectionString, Func<DbContextOptions<TContext>, TContext> make, TimeSpan? lockTimeout, DbConnection? connection)
    {
        _connectionString = connectionString;
        _make = make;
        _lockTimeout = lockTimeout;
        _connection = connection;
    }

    /// <summary>How many times a use case is run at most.</summary>
    public const int Runs = 3;

    private const int Deadlock = 1205;
    private const int LockNotGranted = 1222;
    private const int UniqueConstraintBroken = 2627;
    private const int UniqueIndexBroken = 2601;

    /// <summary>A fresh context, for a read that needs no transaction of its own.</summary>
    public TContext Create() => _make(_connection is null
        ? ModuleDatabase.Options<TContext>(_connectionString, _lockTimeout)
        : ModuleDatabase.Options<TContext>(_connection, _lockTimeout));

    /// <summary>A connection of the module, opened, with the lock time-out set (R6). The caller owns it.</summary>
    public async Task<SqlConnection> OpenConnection(CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await new LockTimeoutInterceptor(_lockTimeout ?? ModuleDatabase.LockTimeout).SetOn(connection, cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>The contexts of the module on a connection the caller holds: every context and every run of a use case is made on it.</summary>
    public ModuleContexts<TContext> On(DbConnection connection) => new(_connectionString, _make, _lockTimeout, connection);

    /// <summary>
    /// Runs the use case with a fresh context, in one transaction that commits when it ends. Any failure but the two
    /// above reaches the caller as it is, and nothing is run again.
    /// </summary>
    public async Task<UseCaseOutcome<T>> Run<T>(Func<TContext, CancellationToken, Task<T>> useCase, CancellationToken cancellationToken)
    {
        for (var run = 1; run <= Runs; run++)
        {
            try
            {
                await using var context = Create();
                await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
                var value = await useCase(context, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new UseCaseOutcome<T>.Done(value);
            }
            catch (Exception error) when (LostALock(error))
            {
            }
        }

        return new UseCaseOutcome<T>.TryAgainLater();
    }

    /// <summary>
    /// Whether a use case is run again after it: SQL Server's errors above, and an application lock that was not granted (CL1 R4).
    /// </summary>
    public static bool LostALock(Exception error)
    {
        for (var at = error; at is not null; at = at.InnerException)
        {
            if (at is SqlException { Number: Deadlock or LockNotGranted } or LockNotGrantedException)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a unique constraint or a unique index refused what a use case wrote: another request wrote first, and has
    /// committed. <see cref="Run{T}"/> does not run a use case again for it.
    /// </summary>
    public static bool LostAKey(DbUpdateException error) =>
        error?.InnerException is SqlException { Number: UniqueConstraintBroken or UniqueIndexBroken };
}
