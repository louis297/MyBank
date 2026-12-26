using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Products.Openings;

/// <summary>What opening a product gave (PE1 R7).</summary>
public abstract record OpenProductOutcome
{
    private OpenProductOutcome()
    {
    }

    /// <summary>The bank has the product from now on.</summary>
    public sealed record Opened : OpenProductOutcome;

    /// <summary>The bank has this product, whoever opened it and whatever its rates are now. Nothing changed.</summary>
    public sealed record AlreadyOpen : OpenProductOutcome;

    /// <summary>The bank has a product with this code, and it is another: what it was opened with is given.</summary>
    public sealed record OpenOtherwise(ProductContent Content) : OpenProductOutcome;

    /// <summary>It is refused for a reason of the bank's business. Nothing was written.</summary>
    public sealed record Refused(ProductRefusal Reason) : OpenProductOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : OpenProductOutcome;
}

/// <summary>
/// The use case that opens a product (PE1 R7, PE2 R8, PE4 R4, PE5 R4), with its first rate set when it pays interest. It is harmless to repeat by what it asks for:
/// that the bank has this product. A product never changes and is never removed, so one that was opened wrongly stays, and the right one gets
/// another code.
/// </summary>
public sealed class ProductOpening(
    ModuleTransactions transactions, BusinessDateTaking taking, DayCounts dayCounts, ChartReading chart, TimeProvider time, ILogger<ProductOpening> logger)
{
    public async Task<OpenProductOutcome> Open(ProductCode code, ProductContent content, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(askedBy);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, code, content, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<OpenProductOutcome>.Done { Value: var outcome })
        {
            return new OpenProductOutcome.TryAgainLater();
        }

        switch (outcome)
        {
            case OpenProductOutcome.Opened:
                logger.LogInformation(
                    "Opened the product {ProductCode} in {Currency}, under the GL account {GlAccountNumber}, pays interest: {PaysInterest}, which {AskedBy} asked for.",
                    code.Value, content.Currency.Code, content.GlAccount.Value, content.PaysInterest, askedBy.Name);
                break;
            case OpenProductOutcome.Refused refused:
                logger.LogInformation("Refused to open the product {ProductCode}: {Reason}.", code.Value, refused.Reason.Word);
                break;
        }

        return outcome;
    }

    private async Task<OpenProductOutcome> Record(ModuleTransaction transaction, ProductCode code, ProductContent content, AskedBy askedBy, CancellationToken cancellationToken)
    {
        if (await taking.Take(transaction, cancellationToken) is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new OpenProductOutcome.TryAgainLater();
        }

        await using var context = transaction.ProductsContext();
        if (await context.Products.AsNoTracking().SingleOrDefaultAsync(row => row.ProductCode == code.Value, cancellationToken) is { } open)
        {
            var firstTiers = await context.RateTiers.AsNoTracking()
                .Where(row => row.ProductCode == code.Value && row.RateSetNumber == RateSetNumber.First.Value)
                .ToListAsync(cancellationToken);
            var its = open.Content(firstTiers);
            return its == content ? new OpenProductOutcome.AlreadyOpen() : new OpenProductOutcome.OpenOtherwise(its);
        }

        if (await Refusal(content, cancellationToken) is { } reason)
        {
            return new OpenProductOutcome.Refused(reason);
        }

        var now = time.GetUtcNow();
        context.Products.Add(new ProductRecord
        {
            ProductCode = code.Value,
            Name = content.Name.Value,
            Currency = content.Currency,
            GlAccountNumber = content.GlAccount.Value,
            PaysInterest = content.PaysInterest,
            DayCount = content.DayCount?.Value,
            InterestExpenseGlAccountNumber = content.InterestGlAccounts?.Expense.Value,
            InterestPayableGlAccountNumber = content.InterestGlAccounts?.Payable.Value,
            InterestHasSubledger = content.InterestGlAccounts is null ? null : false,
            TaxPayableGlAccountNumber = content.TaxPayable?.Value,
            DormancyPeriodDays = content.DormancyPeriod?.Days,
            OpenedOn = businessDate,
            OpenedBy = askedBy.Name,
            OpenedAt = now,
        });
        if (content.Tiers is { } tiers)
        {
            context.AddRateSet(code, RateSetNumber.First, businessDate, tiers, businessDate, askedBy, now);
        }

        await context.SaveChangesAsync(cancellationToken);
        return new OpenProductOutcome.Opened();
    }

    /// <summary>The first reason to refuse the product, or null when there is none.</summary>
    private async Task<ProductRefusal?> Refusal(ProductContent content, CancellationToken cancellationToken)
    {
        if (content.DayCount is { } word && dayCounts.Find(word) is null)
        {
            return new ProductRefusal.UnknownDayCount();
        }

        // A GL account never changes, so what the ledger says of it on a connection of its own still holds when the product is written.
        if (await chart.Read(content.GlAccount, cancellationToken) is not { Content: var glAccount })
        {
            return new ProductRefusal.UnknownGlAccount();
        }

        if (!glAccount.HasSubledger)
        {
            return new ProductRefusal.NoSubledger();
        }

        if (glAccount.Currency != content.Currency)
        {
            return new ProductRefusal.WrongCurrency(glAccount.Currency);
        }

        if (content is not { InterestGlAccounts: { } interest, TaxPayable: { } taxPayable })
        {
            return null;
        }

        foreach (var (number, type) in new[] { (interest.Expense, GlAccountType.Expense), (interest.Payable, GlAccountType.Liability) })
        {
            if (await Fault(number, type, content.Currency, cancellationToken) is { } ofInterest)
            {
                return new ProductRefusal.InterestGlAccount(number, ofInterest);
            }
        }

        return await Fault(taxPayable, GlAccountType.Liability, content.Currency, cancellationToken) is { } ofTax ? new ProductRefusal.TaxGlAccount(taxPayable, ofTax) : null;
    }

    /// <summary>Why the interest or the tax of a product in the currency cannot be booked to the GL account as one of this type, or null when it can (PE2 R8, PE4 R4).</summary>
    private async Task<InterestGlAccountFault?> Fault(GlAccountNumber number, GlAccountType type, Currency currency, CancellationToken cancellationToken) =>
        await chart.Read(number, cancellationToken) switch
        {
            null => InterestGlAccountFault.Unknown,
            { Content: var its } when its.Currency != currency => InterestGlAccountFault.WrongCurrency,
            { Content.HasSubledger: true } => InterestGlAccountFault.HasSubledger,
            { Content: var its } when its.Type != type => InterestGlAccountFault.WrongType,
            _ => null,
        };
}
