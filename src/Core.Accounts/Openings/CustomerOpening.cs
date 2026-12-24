using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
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
    public async Task<OpenCustomerOutcome> Open(RequestId request, CustomerContent content, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(askedBy);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, request, content, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<OpenCustomerOutcome>.Done { Value: var outcome })
        {
            return new OpenCustomerOutcome.TryAgainLater();
        }

        switch (outcome)
        {
            case OpenCustomerOutcome.Opened opened:
                logger.LogInformation(
                    "Opened the customer {CustomerNumber}, {CustomerKind}, for the request {RequestId}, which {AskedBy} sent.",
                    opened.Number.Value, content.Kind.Word(), request.Value, askedBy.Name);
                break;
            case OpenCustomerOutcome.Refused refused:
                logger.LogInformation("Refused to open a customer for the request {RequestId}: {Reason}.", request.Value, refused.Reason.Word);
                break;
            case OpenCustomerOutcome.RequestIdReused:
                logger.LogWarning("{AskedBy} sent the request id {RequestId} again, to open a customer. It opened one with other content.", askedBy.Name, request.Value);
                break;
        }

        return outcome;
    }

    private async Task<OpenCustomerOutcome> Record(ModuleTransaction transaction, RequestId request, CustomerContent content, AskedBy askedBy, CancellationToken cancellationToken)
    {
        var took = await taking.Take(transaction, cancellationToken);
        await using var context = transaction.AccountsContext();

        // What the request opened is told whatever the state of the business date.
        if (await context.Customers.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == request.Value, cancellationToken) is { } before)
        {
            return before.Content() == content ? new OpenCustomerOutcome.AlreadyOpened(CustomerNumber.Of(before.CustomerNumber)) : new OpenCustomerOutcome.RequestIdReused();
        }

        if (took is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new OpenCustomerOutcome.TryAgainLater();
        }

        var series = await context.Lock(NumberSeries.Customer, cancellationToken);
        if (CustomerNumber.OfSerial(series.Taken + 1) is not { } number)
        {
            return new OpenCustomerOutcome.Refused(new OpeningRefusal.NoCustomerNumberLeft());
        }

        series.Taken++;
        context.Customers.Add(new CustomerRecord
        {
            CustomerNumber = number.Value,
            CustomerKind = content.Kind,
            Name = content.Name.Value,
            OpenedOn = businessDate,
            OpenedBy = askedBy.Name,
            OpenedAt = time.GetUtcNow(),
            RequestId = request.Value,
        });
        await context.SaveChangesAsync(cancellationToken);
        return new OpenCustomerOutcome.Opened(number);
    }
}
