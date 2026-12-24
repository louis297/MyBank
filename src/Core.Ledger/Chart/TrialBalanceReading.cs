using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Chart;

/// <summary>
/// The trial balance (CL6 R4, ADR 0008 points 38 and 39). The ledger keeps no figure for it: each answer is added up from the posting lines.
/// It takes no lock and changes nothing, and all that it gives is of one moment.
/// </summary>
public sealed class TrialBalanceReading(ModuleTransactions transactions)
{
    /// <summary>The trial balance as the books stand, over every line that has been recorded, in a picture of its own.</summary>
    public Task<TrialBalance> AsTheBooksStand(CancellationToken cancellationToken) => transactions.Picture(AsTheBooksStand, cancellationToken);

    /// <summary>The trial balance as the books stand, as part of a picture.</summary>
    /// <param name="picture">The module transaction of the picture (CL7 R1).</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<TrialBalance> AsTheBooksStand(ModuleTransaction picture, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        await using var context = picture.LedgerContext();
        var currencies = await context.LedgerCurrencies.AsNoTracking().Select(row => row.Currency).ToListAsync(cancellationToken);
        var accounts = await context.GlAccounts.AsNoTracking().ToListAsync(cancellationToken);
        var sums = await context.PostingLines
            .GroupBy(line => new { line.GlAccountId, line.Side })
            .Select(lines => new { lines.Key.GlAccountId, lines.Key.Side, Sum = lines.Sum(line => EF.Property<decimal>(line, "_amount")) })
            .ToDictionaryAsync(lines => (lines.GlAccountId, lines.Side), lines => lines.Sum, cancellationToken);
        return TrialBalance.Of(currencies.Select(currency => CurrencyTrialBalance.Of(currency, accounts.Where(row => row.Currency == currency).Select(Row))));

        TrialBalanceRow Row(GlAccountRecord row) => new(GlAccountNumber.Of(row.GlAccountNumber), row.Content(), Sum(row, Side.Debit), Sum(row, Side.Credit));
        Money Sum(GlAccountRecord row, Side side) => Money.Of(sums.GetValueOrDefault((row.GlAccountId, side)), row.Currency);
    }
}
