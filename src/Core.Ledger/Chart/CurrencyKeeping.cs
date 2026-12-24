using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Chart;

/// <summary>What keeping a currency gave (CL3 R7).</summary>
public abstract record KeepCurrencyOutcome
{
    private KeepCurrencyOutcome()
    {
    }

    /// <summary>The new core keeps its books in the currency from now on.</summary>
    public sealed record Kept : KeepCurrencyOutcome;

    /// <summary>It is a ledger currency, whoever added it. Nothing changed.</summary>
    public sealed record AlreadyKept : KeepCurrencyOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : KeepCurrencyOutcome;
}

/// <summary>
/// The use case that makes a currency a ledger currency (CL3 R7): one that the new core keeps its books in. It is harmless to repeat
/// by what it asks for. A ledger currency is never removed.
/// </summary>
public sealed class CurrencyKeeping(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<CurrencyKeeping> logger)
{
    public async Task<KeepCurrencyOutcome> Keep(Currency currency, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentNullException.ThrowIfNull(askedBy);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, currency, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<KeepCurrencyOutcome>.Done { Value: var outcome })
        {
            return new KeepCurrencyOutcome.TryAgainLater();
        }

        if (outcome is KeepCurrencyOutcome.Kept)
        {
            logger.LogInformation("Added the ledger currency {Currency}, which {AskedBy} asked for.", currency.Code, askedBy.Name);
        }

        return outcome;
    }

    private async Task<KeepCurrencyOutcome> Record(ModuleTransaction transaction, Currency currency, AskedBy askedBy, CancellationToken cancellationToken)
    {
        if (await taking.Take(transaction, cancellationToken) is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new KeepCurrencyOutcome.TryAgainLater();
        }

        await using var context = transaction.LedgerContext();
        if (await context.LedgerCurrencies.AnyAsync(row => row.Currency == currency, cancellationToken))
        {
            return new KeepCurrencyOutcome.AlreadyKept();
        }

        context.LedgerCurrencies.Add(new LedgerCurrencyRecord { Currency = currency, KeptOn = businessDate, KeptBy = askedBy.Name, KeptAt = time.GetUtcNow() });
        await context.SaveChangesAsync(cancellationToken);
        return new KeepCurrencyOutcome.Kept();
    }
}
