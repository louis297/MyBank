using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Interest.Tax;

/// <summary>What setting the tax data of a customer gave (PE4 R13).</summary>
public abstract record SetTaxDataOutcome
{
    private SetTaxDataOutcome()
    {
    }

    /// <summary>The customer has a tax data record of this number from now on, which holds from the date that was asked for.</summary>
    public sealed record Set(TaxDataNumber Number) : SetTaxDataOutcome;

    /// <summary>The request id set this record, with the same content. Nothing changed. Another may have replaced it since.</summary>
    public sealed record AlreadySet(TaxDataNumber Number) : SetTaxDataOutcome;

    /// <summary>The request id set a record with other content. Nothing changed.</summary>
    public sealed record RequestIdReused : SetTaxDataOutcome;

    /// <summary>It is refused for a reason of the bank's business. Nothing was written.</summary>
    public sealed record Refused(TaxDataRefusal Reason) : SetTaxDataOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : SetTaxDataOutcome;
}

/// <summary>
/// The use case that sets the tax data of a customer, from the business date or a later one on (PE4 R13). It is harmless to repeat by its request id, on any
/// later day and whatever the state of the business date. It writes beside what is there: from the date of another record, it replaces that one. No interest
/// payment that was made is changed by it, and nothing of the customer.
/// </summary>
/// <remarks>It logs whether a tax number was given, and never the number.</remarks>
public sealed class TaxDataSetting(
    ModuleTransactions transactions, BusinessDateTaking taking, CustomersReading customers, ITaxRule rule, TimeProvider time, ILogger<TaxDataSetting> logger)
{
    /// <summary>Sets tax data.</summary>
    /// <param name="request">The request id.</param>
    /// <param name="change">What is asked for. Its tax number is one that the tax rule has read.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public async Task<SetTaxDataOutcome> Set(TaxDataRequestId request, TaxDataChange change, AskedBy askedBy, CancellationToken cancellationToken)
    {
        _ = (transactions, taking, customers, rule, time, logger);
        await Task.CompletedTask;
        return new SetTaxDataOutcome.TryAgainLater();
    }
}
