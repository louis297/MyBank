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
    /// <summary>How many runs the use case has at most: each request that is set at the same moment for the same customer may cost it one.</summary>
    private const int Runs = 10;

    /// <summary>Sets tax data.</summary>
    /// <param name="request">The request id.</param>
    /// <param name="change">What is asked for. Its tax number is one that the tax rule has read.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public async Task<SetTaxDataOutcome> Set(TaxDataRequestId request, TaxDataChange change, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(askedBy);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, request, change, askedBy, token), Runs, cancellationToken);
        if (run is not UseCaseOutcome<SetTaxDataOutcome>.Done { Value: var outcome })
        {
            return new SetTaxDataOutcome.TryAgainLater();
        }

        switch (outcome)
        {
            case SetTaxDataOutcome.Set set:
                logger.LogInformation(
                    "Set the tax data of the customer {CustomerNumber}: the record {TaxDataNumber} holds from {HoldsFrom}, for the request {RequestId}, which {AskedBy} sent. Tax number given: {TaxNumberGiven}. Rate chosen: {RateChosen}. Exempt: {Exempt}.",
                    change.Customer.Value, set.Number.Value, change.HoldsFrom.ToString(), request.Value, askedBy.Name, change.TaxData.TaxNumber is not null, change.TaxData.ChosenRate is not null,
                    change.TaxData.Exempt);
                break;
            case SetTaxDataOutcome.Refused refused:
                logger.LogInformation("Refused to set the tax data of the customer {CustomerNumber}: {Reason}.", change.Customer.Value, refused.Reason.Word);
                break;
            case SetTaxDataOutcome.RequestIdReused:
                logger.LogWarning("{AskedBy} sent the request id {RequestId} again, to set tax data. It set other tax data.", askedBy.Name, request.Value);
                break;
        }

        return outcome;
    }

    private async Task<SetTaxDataOutcome> Record(ModuleTransaction transaction, TaxDataRequestId request, TaxDataChange change, AskedBy askedBy, CancellationToken cancellationToken)
    {
        var took = await taking.Take(transaction, cancellationToken);
        await using var context = transaction.InterestContext();

        // What the request set is told whatever the state of the business date.
        if (await context.CustomerTaxData.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == request.Value, cancellationToken) is { } before)
        {
            return before.Change() == change ? new SetTaxDataOutcome.AlreadySet(TaxDataNumber.Of(before.TaxDataNumber)) : new SetTaxDataOutcome.RequestIdReused();
        }

        if (took is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new SetTaxDataOutcome.TryAgainLater();
        }

        var customer = (await customers.Read([change.Customer], cancellationToken)).SingleOrDefault();
        TaxDataRefusal? refusal = customer switch
        {
            null => new TaxDataRefusal.UnknownCustomer(),
            _ when change.HoldsFrom < businessDate => new TaxDataRefusal.BeforeBusinessDate(businessDate),
            _ when rule.ReasonToRefuse(customer.Kind, change.TaxData, change.HoldsFrom) is { } word => new TaxDataRefusal.NotAllowed(word),
            _ => null,
        };
        if (refusal is not null)
        {
            return new SetTaxDataOutcome.Refused(refusal);
        }

        // No lock is taken on the customer: of two that take one number, the key refuses one, which is run again.
        var last = await context.CustomerTaxData.Where(row => row.CustomerNumber == change.Customer.Value).MaxAsync(row => (int?)row.TaxDataNumber, cancellationToken);
        var number = TaxDataNumber.After(last is { } its ? TaxDataNumber.Of(its) : null);
        context.CustomerTaxData.Add(new CustomerTaxDataRecord
        {
            CustomerNumber = change.Customer.Value,
            TaxDataNumber = number.Value,
            HoldsFrom = change.HoldsFrom,
            TaxNumber = change.TaxData.TaxNumber?.Value,
            ChosenRate = change.TaxData.ChosenRate?.Value,
            Exempt = change.TaxData.Exempt,
            SetOn = businessDate,
            SetBy = askedBy.Name,
            SetAt = time.GetUtcNow(),
            RequestId = request.Value,
        });
        await context.SaveChangesAsync(cancellationToken);
        return new SetTaxDataOutcome.Set(number);
    }
}
