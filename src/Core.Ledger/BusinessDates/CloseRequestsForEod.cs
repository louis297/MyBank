using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.BusinessDates;

/// <summary>
/// What the ledger gives EOD of the close requests (PE3 R9), and nothing but EOD calls: which close is asked for, and the two ways in which a
/// request ends. A read takes no lock. Each write is one statement that names the state <c>requested</c> which it changes from, and does not
/// wait for the business date lock (CL1 R9). When the store does not grant its locks the requests stay as they are, and the next tick ends them.
/// </summary>
public sealed class CloseRequestsForEod(ModuleContexts<LedgerDbContext> contexts, TimeProvider time, ILogger<CloseRequestsForEod> logger)
{
    /// <summary>
    /// The latest date that a request in the state <c>requested</c> names, among those that name this date or a later one, or null. The close of
    /// every business date up to it is asked for.
    /// </summary>
    public async Task<BusinessDate?> LatestAskedFor(BusinessDate from, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await context.CloseRequests.AsNoTracking()
            .Where(row => row.State == CloseRequestState.Requested && row.BusinessDate >= from)
            .OrderByDescending(row => row.BusinessDate)
            .Select(row => (BusinessDate?)row.BusinessDate)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>Marks every request done that is still <c>requested</c> and names a date before the business date (CL1 R21).</summary>
    public Task EndThoseOfClosedDates(BusinessDate businessDate, CancellationToken cancellationToken) =>
        End(rows => rows.Where(row => row.BusinessDate < businessDate), CloseRequestState.Done, null, cancellationToken);

    /// <summary>Refuses the request for the business date, when one is still <c>requested</c>: on the real calendar it closes no date that is not due (CL1 R21).</summary>
    public async Task Refuse(BusinessDate businessDate, CancellationToken cancellationToken)
    {
        if (await End(rows => rows.Where(row => row.BusinessDate == businessDate), CloseRequestState.Refused, CloseRefusalReason.NotDue, cancellationToken) > 0)
        {
            logger.LogInformation("Refused the request to close the business date {BusinessDate}: {Reason}.", businessDate, StoreWords.Of(CloseRefusalReason.NotDue));
        }
    }

    /// <summary>Ends the requests that are still requested among some, and says how many. One that has ended stays as it is (CL1 R18).</summary>
    private async Task<int> End(
        Func<IQueryable<CloseRequestRecord>, IQueryable<CloseRequestRecord>> some, CloseRequestState state, CloseRefusalReason? reason, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var run = await contexts.Run(
            (context, token) => some(context.CloseRequests)
                .Where(row => row.State == CloseRequestState.Requested)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, state).SetProperty(row => row.RefusalReason, reason).SetProperty(row => row.EndedAt, now), token),
            cancellationToken);
        if (run is UseCaseOutcome<int>.Done { Value: var ended })
        {
            return ended;
        }

        logger.LogWarning("The close requests are not marked {State} yet: the store did not grant its locks three times.", StoreWords.Of(state));
        return 0;
    }
}
