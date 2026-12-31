using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;

namespace MyBank.Core.Ledger.Batches;

/// <summary>What the use cases and the read of a batch share: the two rows as one record, and the log entry of a refusal.</summary>
internal static class BatchRows
{
    public static async Task<Batch?> Read(LedgerDbContext context, BatchNumber number, CancellationToken cancellationToken)
    {
        var rows = await (
            from begun in context.BatchesBegun.AsNoTracking()
            where begun.BatchNumber == number.Value
            join its in context.BatchesEnded on begun.BatchNumber equals its.BatchNumber into ends
            from ended in ends.DefaultIfEmpty()
            select new { Begun = begun, Ended = ended }).SingleOrDefaultAsync(cancellationToken);
        return rows is null ? null : new Batch(
            number,
            PackageName.Of(rows.Begun.Package),
            rows.Begun.AsAt,
            new BatchStep(rows.Begun.BegunOn, AskedBy.Of(rows.Begun.BegunBy), rows.Begun.BegunAt),
            rows.Ended is { } end ? new BatchStep(end.EndedOn, AskedBy.Of(end.EndedBy), end.EndedAt) : null);
    }

    /// <summary>One number under two packages, or loaded twice, may be a mistake of the caller, so it is a warning (MG5 R12).</summary>
    public static void LogRefusal(this ILogger logger, BatchNumber number, PackageName package, BatchRefusal reason) => logger.Log(
        reason is BatchRefusal.OtherPackage or BatchRefusal.BatchLoaded ? LogLevel.Warning : LogLevel.Information,
        "Refused the batch {BatchNumber} with the package {Package}: {RefusalReason}.",
        number.Value,
        package.ToLogText(),
        reason.Word);
}
