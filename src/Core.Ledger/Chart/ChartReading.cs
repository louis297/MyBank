using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Chart;

/// <summary>The chart of accounts, with the currencies it may be in (CL3 R10).</summary>
/// <param name="Currencies">The ledger currencies, in the order of their codes.</param>
public sealed record ChartOfAccounts(IReadOnlyList<LedgerCurrency> Currencies);

/// <summary>A currency that the new core keeps its books in (CL3 R7).</summary>
/// <param name="Currency">The currency.</param>
/// <param name="KeptOn">The business date on which it was added.</param>
/// <param name="KeptBy">The name of who added it.</param>
/// <param name="KeptAt">The system time at which it was added.</param>
public sealed record LedgerCurrency(Currency Currency, BusinessDate KeptOn, string KeptBy, DateTimeOffset KeptAt);

/// <summary>The reads of the chart (CL3 R10). They take no lock and change nothing.</summary>
public sealed class ChartReading(ModuleContexts<LedgerDbContext> contexts)
{
    public async Task<ChartOfAccounts> Read(CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        var currencies = await context.LedgerCurrencies.AsNoTracking()
            .OrderBy(row => row.Currency)
            .Select(row => new LedgerCurrency(row.Currency, row.KeptOn, row.KeptBy, row.KeptAt))
            .ToListAsync(cancellationToken);
        return new ChartOfAccounts(currencies);
    }
}
