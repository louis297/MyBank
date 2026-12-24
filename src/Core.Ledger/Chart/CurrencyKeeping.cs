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
    public Task<KeepCurrencyOutcome> Keep(Currency currency, AskedBy askedBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions} {taking} {time} {logger}");
}
