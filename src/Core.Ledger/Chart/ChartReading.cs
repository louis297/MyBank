using System.Data;
using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Chart;

/// <summary>The chart of accounts, with the currencies that it may be in (CL3 R10).</summary>
/// <param name="Currencies">The ledger currencies, in the order of their codes.</param>
/// <param name="GlAccounts">Every GL account, in the order of the GL account numbers.</param>
public sealed record ChartOfAccounts(IReadOnlyList<LedgerCurrency> Currencies, IReadOnlyList<GlAccount> GlAccounts);

/// <summary>A currency that the new core keeps its books in (CL3 R7).</summary>
/// <param name="Currency">The currency.</param>
/// <param name="KeptOn">The business date on which it was added.</param>
/// <param name="KeptBy">The name of who added it.</param>
/// <param name="KeptAt">The system time at which it was added.</param>
public sealed record LedgerCurrency(Currency Currency, BusinessDate KeptOn, string KeptBy, DateTimeOffset KeptAt);

/// <summary>A GL account (CL3 R8). It has no balance here, and its id is told to nobody.</summary>
/// <param name="Number">Its number.</param>
/// <param name="Content">Its name, its type, its currency, and whether accounts stand under it.</param>
/// <param name="OpenedOn">The business date on which it was opened.</param>
/// <param name="OpenedBy">The name of who opened it.</param>
/// <param name="OpenedAt">The system time at which it was opened.</param>
public sealed record GlAccount(GlAccountNumber Number, GlAccountContent Content, BusinessDate OpenedOn, string OpenedBy, DateTimeOffset OpenedAt);

/// <summary>The reads of the chart (CL3 R10). They take no lock and change nothing.</summary>
public sealed class ChartReading(ModuleContexts<LedgerDbContext> contexts)
{
    /// <summary>The whole chart. Its two statements run in one SNAPSHOT transaction, so that they give one picture (ADR 0002 point 40).</summary>
    public async Task<ChartOfAccounts> Read(CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Snapshot, cancellationToken);
        var currencies = await context.LedgerCurrencies.AsNoTracking()
            .OrderBy(row => row.Currency)
            .Select(row => new LedgerCurrency(row.Currency, row.KeptOn, row.KeptBy, row.KeptAt))
            .ToListAsync(cancellationToken);
        var accounts = await context.GlAccounts.AsNoTracking().OrderBy(row => row.GlAccountNumber).ToListAsync(cancellationToken);
        return new ChartOfAccounts(currencies, accounts.ConvertAll(row => row.GlAccount()));
    }

    /// <summary>One GL account, or null when the chart has none with the number.</summary>
    public async Task<GlAccount?> Read(GlAccountNumber number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(number);
        await using var context = contexts.Create();
        return (await context.GlAccounts.AsNoTracking().SingleOrDefaultAsync(row => row.GlAccountNumber == number.Value, cancellationToken))?.GlAccount();
    }
}
