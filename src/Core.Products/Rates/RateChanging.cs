using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Store;
using MyBank.Platform;

namespace MyBank.Core.Products.Rates;

/// <summary>What changing the rates of a product gave (PE1 R12).</summary>
public abstract record ChangeRatesOutcome
{
    private ChangeRatesOutcome()
    {
    }

    /// <summary>The product has a rate set of this number from now on, which holds from the date that was asked for.</summary>
    public sealed record Changed(RateSetNumber Number) : ChangeRatesOutcome;

    /// <summary>The request id made this rate set, with the same content. Nothing changed. Another may have replaced it since.</summary>
    public sealed record AlreadyChanged(RateSetNumber Number) : ChangeRatesOutcome;

    /// <summary>The request id made a rate set with other content. Nothing changed.</summary>
    public sealed record RequestIdReused : ChangeRatesOutcome;

    /// <summary>It is refused for a reason of the bank's business. Nothing was written.</summary>
    public sealed record Refused(ProductRefusal Reason) : ChangeRatesOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : ChangeRatesOutcome;
}

/// <summary>
/// The use case that changes the rates of a product from a later business date on (PE1 R12). It is harmless to repeat by its request id, on any
/// later day and whatever the state of the business date. A change never touches the rates of a date that has come, and it writes beside what is
/// there: from the date of another rate set, it replaces that one.
/// </summary>
public sealed class RateChanging(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<RateChanging> logger)
{
    public async Task<ChangeRatesOutcome> Change(RequestId request, RateChange change, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(askedBy);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, request, change, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<ChangeRatesOutcome>.Done { Value: var outcome })
        {
            return new ChangeRatesOutcome.TryAgainLater();
        }

        switch (outcome)
        {
            case ChangeRatesOutcome.Changed changed:
                logger.LogInformation(
                    "Changed the rates of the product {ProductCode}: the rate set {RateSetNumber} holds from {HoldsFrom}, for the request {RequestId}, which {AskedBy} sent.",
                    change.Product.Value, changed.Number.Value, change.HoldsFrom.ToString(), request.Value, askedBy.Name);
                break;
            case ChangeRatesOutcome.Refused refused:
                logger.LogInformation("Refused to change the rates of the product {ProductCode}: {Reason}.", change.Product.Value, refused.Reason.Word);
                break;
            case ChangeRatesOutcome.RequestIdReused:
                logger.LogWarning("{AskedBy} sent the request id {RequestId} again, to change the rates of a product. It made a change with other content.", askedBy.Name, request.Value);
                break;
        }

        return outcome;
    }

    private async Task<ChangeRatesOutcome> Record(ModuleTransaction transaction, RequestId request, RateChange change, AskedBy askedBy, CancellationToken cancellationToken)
    {
        var took = await taking.Take(transaction, cancellationToken);
        await using var context = transaction.ProductsContext();

        // What the request changed is told whatever the state of the business date.
        if (await context.RateSets.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == request.Value, cancellationToken) is { } before)
        {
            var its = await context.RateTiers.AsNoTracking()
                .Where(row => row.ProductCode == before.ProductCode && row.RateSetNumber == before.RateSetNumber)
                .ToListAsync(cancellationToken);
            return new RateChange(ProductCode.Of(before.ProductCode), before.HoldsFrom, its.Tiers()) == change
                ? new ChangeRatesOutcome.AlreadyChanged(RateSetNumber.Of(before.RateSetNumber))
                : new ChangeRatesOutcome.RequestIdReused();
        }

        if (took is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new ChangeRatesOutcome.TryAgainLater();
        }

        var product = await context.Products.AsNoTracking().SingleOrDefaultAsync(row => row.ProductCode == change.Product.Value, cancellationToken);
        ProductRefusal? refusal = product switch
        {
            null => new ProductRefusal.UnknownProduct(),
            { PaysInterest: false } => new ProductRefusal.PaysNoInterest(),
            _ when product.Currency != change.Tiers.Currency => new ProductRefusal.WrongCurrency(product.Currency),
            _ when change.HoldsFrom <= businessDate => new ProductRefusal.NotAfterBusinessDate(businessDate),
            _ => null,
        };
        if (refusal is not null)
        {
            return new ChangeRatesOutcome.Refused(refusal);
        }

        await context.Lock(change.Product, cancellationToken);
        var last = await context.RateSets.Where(row => row.ProductCode == change.Product.Value).MaxAsync(row => row.RateSetNumber, cancellationToken);
        var number = RateSetNumber.Of(last).Next();
        context.AddRateSet(change.Product, number, change.HoldsFrom, change.Tiers, businessDate, askedBy, time.GetUtcNow(), request);
        await context.SaveChangesAsync(cancellationToken);
        return new ChangeRatesOutcome.Changed(number);
    }
}
