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

    /// <summary>A fresh context, for a read that needs no transaction of its own.</summary>
    public TContext Create() => make(ModuleDatabase.Options<TContext>(connectionString, lockTimeout));

    /// <summary>
    /// Runs the use case with a fresh context, in one transaction that commits when it ends. Any failure but the two
    /// above reaches the caller as it is, and nothing is run again.
    /// </summary>
    public Task<UseCaseOutcome<T>> Run<T>(Func<TContext, CancellationToken, Task<T>> useCase, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
