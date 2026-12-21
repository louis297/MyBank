using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MyBank.Platform;

/// <summary>
/// The contexts of one module over its module connection string (CH2 R6), and the running of a use case in one
/// transaction, again from its start when SQL Server ends it as the victim of a deadlock (1205) or a lock is not
/// granted in time (1222), at most three times in all (ADR 0002 point 42, CH2 R9).
/// </summary>
public sealed class ModuleContexts<TContext>(string connectionString, Func<DbContextOptions<TContext>, TContext> make, TimeSpan? lockTimeout = null)
    where TContext : DbContext
{
    /// <summary>How many times a use case is run at most.</summary>
    public const int Runs = 3;

    private const int Deadlock = 1205;
    private const int LockNotGranted = 1222;

    /// <summary>A fresh context, for a read that needs no transaction of its own.</summary>
    public TContext Create() => make(ModuleDatabase.Options<TContext>(connectionString, lockTimeout));

    /// <summary>A connection of the module, opened, with the lock time-out set (R6). The caller owns it.</summary>
    public Task<SqlConnection> OpenConnection(CancellationToken cancellationToken) => throw new NotImplementedException();

    /// <summary>The contexts of the module on a connection the caller holds: every context and every run of a use case is made on it.</summary>
    public ModuleContexts<TContext> On(System.Data.Common.DbConnection connection) => throw new NotImplementedException();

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

    /// <summary>The numbers of SQL Server's errors after which a use case is run again.</summary>
    public static bool LostALock(Exception error)
    {
        for (var at = error; at is not null; at = at.InnerException)
        {
            if (at is SqlException { Number: Deadlock or LockNotGranted })
            {
                return true;
            }
        }

        return false;
    }
}
