using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Openings;

/// <summary>What opening an account gave (CL2 R12).</summary>
public abstract record OpenAccountOutcome
{
    private OpenAccountOutcome()
    {
    }

    /// <summary>The customer has the account from now on, under this number.</summary>
    public sealed record Opened(AccountNumber Number) : OpenAccountOutcome;

    /// <summary>The request id opened this account, with the same content. Nothing changed.</summary>
    public sealed record AlreadyOpened(AccountNumber Number) : OpenAccountOutcome;

    /// <summary>The request id opened an account with other content. Nothing changed.</summary>
    public sealed record RequestIdReused : OpenAccountOutcome;

    /// <summary>It is refused for a reason of the bank's business. Nothing was written.</summary>
    public sealed record Refused(OpeningRefusal Reason) : OpenAccountOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : OpenAccountOutcome;
}

/// <summary>
/// The use case that opens an account for a customer, under a GL account of the ledger (CL2 R12). It is harmless to repeat by its request
/// id, on any later day and whatever the state of the business date. The account number is what the core's rule gives. Nothing is posted.
/// </summary>
public sealed class AccountOpening(
    ModuleTransactions transactions, BusinessDateTaking taking, ChartReading chart, IAccountNumberRule rule, TimeProvider time, ILogger<AccountOpening> logger)
{
    public Task<OpenAccountOutcome> Open(RequestId request, AccountContent content, AskedBy askedBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions} {taking} {chart} {rule} {time} {logger}");
}
