using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Openings;

/// <summary>What opening a customer gave (CL2 R7).</summary>
public abstract record OpenCustomerOutcome
{
    private OpenCustomerOutcome()
    {
    }

    /// <summary>The core has the customer from now on, under this number.</summary>
    public sealed record Opened(CustomerNumber Number) : OpenCustomerOutcome;

    /// <summary>The request id opened this customer, with the same content. Nothing changed.</summary>
    public sealed record AlreadyOpened(CustomerNumber Number) : OpenCustomerOutcome;

    /// <summary>The request id opened a customer with other content. Nothing changed.</summary>
    public sealed record RequestIdReused : OpenCustomerOutcome;

    /// <summary>It is refused for a reason of the bank's business. Nothing was written.</summary>
    public sealed record Refused(OpeningRefusal Reason) : OpenCustomerOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : OpenCustomerOutcome;
}

/// <summary>
/// The use case that opens a customer (CL2 R7). It is harmless to repeat by its request id, on any later day and whatever the state of the
/// business date. The core issues the customer number.
/// </summary>
public sealed class CustomerOpening(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<CustomerOpening> logger)
{
    public Task<OpenCustomerOutcome> Open(RequestId request, CustomerContent content, AskedBy askedBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions} {taking} {time} {logger}");
}
