using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.BusinessDates;

/// <summary>
/// What the ledger gives EOD of the close requests (PE3 R9), and nothing but EOD calls: which close is asked for, and the two ways in which a
/// request ends. A read takes no lock. Each write is one statement that names the state <c>requested</c> which it changes from, and does not
/// wait for the business date lock (CL1 R9). When the store does not grant its locks the requests stay as they are, and the next tick ends them.
/// </summary>
public sealed class CloseRequestsForEod
{
    private readonly ModuleContexts<LedgerDbContext> _contexts;
    private readonly TimeProvider _time;
    private readonly ILogger<CloseRequestsForEod> _logger;

    public CloseRequestsForEod(ModuleContexts<LedgerDbContext> contexts, TimeProvider time, ILogger<CloseRequestsForEod> logger) =>
        (_contexts, _time, _logger) = (contexts, time, logger);

    /// <summary>
    /// The latest date that a request in the state <c>requested</c> names, among those that name this date or a later one, or null. The close of
    /// every business date up to it is asked for.
    /// </summary>
    public Task<BusinessDate?> LatestAskedFor(BusinessDate from, CancellationToken cancellationToken) => throw new NotImplementedException();

    /// <summary>Marks every request done that is still <c>requested</c> and names a date before the business date (CL1 R21).</summary>
    public Task EndThoseOfClosedDates(BusinessDate businessDate, CancellationToken cancellationToken) => throw new NotImplementedException();

    /// <summary>Refuses the request for the business date, when one is still <c>requested</c>: on the real calendar it closes no date that is not due (CL1 R21).</summary>
    public Task Refuse(BusinessDate businessDate, CancellationToken cancellationToken) => throw new NotImplementedException();
}
