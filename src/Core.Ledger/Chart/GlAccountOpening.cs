using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;

namespace MyBank.Core.Ledger.Chart;

/// <summary>What opening a GL account gave (CL3 R9).</summary>
public abstract record OpenGlAccountOutcome
{
    private OpenGlAccountOutcome()
    {
    }

    /// <summary>The chart has the GL account from now on.</summary>
    public sealed record Opened : OpenGlAccountOutcome;

    /// <summary>The chart has this GL account, whoever opened it. Nothing changed.</summary>
    public sealed record AlreadyOpen : OpenGlAccountOutcome;

    /// <summary>The chart has a GL account with this number, and it is another: what it holds is given.</summary>
    public sealed record OpenOtherwise(GlAccountContent Content) : OpenGlAccountOutcome;

    /// <summary>The new core does not keep its books in the currency.</summary>
    public sealed record NotALedgerCurrency : OpenGlAccountOutcome;

    /// <summary>A subledger was asked for, and accounts stand only under a liability.</summary>
    public sealed record NoSubledgerForType : OpenGlAccountOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : OpenGlAccountOutcome;
}

/// <summary>
/// The use case that opens a GL account (CL3 R9). It is harmless to repeat by what it asks for: that the chart has this GL account. A
/// GL account never changes and is never removed, so one that was opened wrongly stays, and the right one gets another number.
/// </summary>
public sealed class GlAccountOpening(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<GlAccountOpening> logger)
{
    public async Task<OpenGlAccountOutcome> Open(GlAccountNumber number, GlAccountContent content, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(number);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(askedBy);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, number, content, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<OpenGlAccountOutcome>.Done { Value: var outcome })
        {
            return new OpenGlAccountOutcome.TryAgainLater();
        }

        if (outcome is OpenGlAccountOutcome.Opened)
        {
            logger.LogInformation(
                "Opened the GL account {GlAccountNumber}, {GlAccountType}, in {Currency}, which {AskedBy} asked for.",
                number.Value,
                StoreWords.Of(content.Type),
                content.Currency.Code,
                askedBy.Name);
        }

        return outcome;
    }

    private async Task<OpenGlAccountOutcome> Record(ModuleTransaction transaction, GlAccountNumber number, GlAccountContent content, AskedBy askedBy, CancellationToken cancellationToken)
    {
        if (await taking.Take(transaction, cancellationToken) is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new OpenGlAccountOutcome.TryAgainLater();
        }

        await using var context = transaction.LedgerContext();
        if (await context.GlAccounts.AsNoTracking().SingleOrDefaultAsync(row => row.GlAccountNumber == number.Value, cancellationToken) is { } open)
        {
            var its = open.Content();
            return its == content ? new OpenGlAccountOutcome.AlreadyOpen() : new OpenGlAccountOutcome.OpenOtherwise(its);
        }

        if (!await context.LedgerCurrencies.AnyAsync(row => row.Currency == content.Currency, cancellationToken))
        {
            return new OpenGlAccountOutcome.NotALedgerCurrency();
        }

        if (content.HasSubledger && !content.Type.MayHaveSubledger())
        {
            return new OpenGlAccountOutcome.NoSubledgerForType();
        }

        context.GlAccounts.Add(new GlAccountRecord
        {
            GlAccountNumber = number.Value,
            Name = content.Name.Value,
            GlAccountType = content.Type,
            Currency = content.Currency,
            HasSubledger = content.HasSubledger,
            OpenedOn = businessDate,
            OpenedBy = askedBy.Name,
            OpenedAt = time.GetUtcNow(),
        });
        await context.SaveChangesAsync(cancellationToken);
        return new OpenGlAccountOutcome.Opened();
    }
}
