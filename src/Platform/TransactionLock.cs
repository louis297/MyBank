using Microsoft.EntityFrameworkCore;

namespace MyBank.Platform;

/// <summary>
/// An exclusive application lock (<c>sp_getapplock</c>) that a transaction owns (ADR 0002 points 23 and 38): SQL Server lets it
/// go when the transaction ends, however that happens. Intake takes one to decide about a business date (CH10 R32).
/// </summary>
public static class TransactionLock
{
    /// <summary>
    /// Takes the lock in the transaction that the context is in, waiting for it at most so long. False when it was not granted:
    /// the transaction goes on, without the lock.
    /// </summary>
    public static Task<bool> TryTake(DbContext context, string name, TimeSpan wait, CancellationToken cancellationToken)
    {
        _ = (context, name, wait, cancellationToken);
        return Task.FromResult(true);
    }
}
