using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.BusinessDates;

/// <summary>
/// The close of a business date (CL1 R15 to R17): its start and its finish, each in a transaction of its own that holds the
/// business date lock in exclusive mode. Whoever calls it, the rule decides whether the date closes.
/// </summary>
public sealed class BusinessDateClosing(ModuleTransactions transactions, BankCalendar calendar, TimeProvider time, ILogger<BusinessDateClosing> logger)
{
    /// <summary>
    /// Closes the business date: starts the close, and finishes it. A close that stopped between the two is ended by the next one
    /// of the same date. Of two closes at once each finds the work of the other done, and one of them answers already closed.
    /// </summary>
    public Task<CloseOutcome> Close(BusinessDate date, CancellationToken cancellationToken) => throw new NotImplementedException($"{transactions} {calendar} {time} {logger}");

    /// <summary>Starts the close of the business date. From then on the core takes no change from outside EOD.</summary>
    public Task<StartCloseOutcome> Start(BusinessDate date, CancellationToken cancellationToken) => throw new NotImplementedException();

    /// <summary>Finishes the close of the business date: it is closed, and the calendar day after it is open, both or neither.</summary>
    public Task<FinishCloseOutcome> Finish(BusinessDate date, CancellationToken cancellationToken) => throw new NotImplementedException();
}
