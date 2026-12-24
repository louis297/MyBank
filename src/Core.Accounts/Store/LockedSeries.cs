using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;

namespace MyBank.Core.Accounts.Store;

/// <summary>The row of a series, for the transaction that takes a serial of it (CL2 R14).</summary>
public static class LockedSeries
{
    /// <summary>
    /// Reads the row with an update lock, which is held to the end of the transaction: openings of one series are made one after the
    /// other, and none of the other series waits. The business date lock is taken before it.
    /// </summary>
    /// <returns>The row, which the context tracks: the caller moves its count on.</returns>
    public static async Task<NumberSeriesRecord> Lock(this AccountsDbContext context, NumberSeries series, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var rows = await context.NumberSeries
            .FromSql($"SELECT * FROM core.NumberSeries WITH (UPDLOCK, ROWLOCK, FORCESEEK) WHERE Series = {StoreWords.Of(series)}")
            .ToListAsync(cancellationToken);
        return rows.Single();
    }
}
