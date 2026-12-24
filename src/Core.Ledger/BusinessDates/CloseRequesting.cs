using Microsoft.Extensions.Logging;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.BusinessDates;

/// <summary>What asking for a close gave (CL1 R19).</summary>
public abstract record RequestCloseOutcome
{
    private RequestCloseOutcome()
    {
    }

    /// <summary>The request is recorded. EOD takes it up, in bank-worker.</summary>
    public sealed record Recorded : RequestCloseOutcome;

    /// <summary>There is a request for the date, whoever asked and whatever became of it.</summary>
    public sealed record AlreadyRequested : RequestCloseOutcome;

    /// <summary>The date is before the business date.</summary>
    public sealed record AlreadyClosed : RequestCloseOutcome;

    /// <summary>The date is after the business date, which is given.</summary>
    public sealed record NotTheBusinessDate(BusinessDate BusinessDate) : RequestCloseOutcome;

    public sealed record NoBusinessDate : RequestCloseOutcome;

    /// <summary>The store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : RequestCloseOutcome;
}

/// <summary>
/// The use case by which an operator asks for the close of the business date (CL1 R19). It records the request and closes nothing:
/// EOD carries it out, in bank-worker. It is harmless to repeat by the date that it names.
/// </summary>
public sealed class CloseRequesting(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<CloseRequesting> logger)
{
    public Task<RequestCloseOutcome> Request(BusinessDate date, string operatorName, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions} {taking} {time} {logger}");
}
