using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Chart;

/// <summary>What the read of the trial balance at the close of a business date answers (CL6 R5).</summary>
public abstract record TrialBalanceAnswer
{
    private TrialBalanceAnswer()
    {
    }

    /// <summary>The trial balance as the books stood.</summary>
    public sealed record Found(TrialBalance TrialBalance) : TrialBalanceAnswer;

    /// <summary>The core neither has the date nor has had it.</summary>
    public sealed record UnknownBusinessDate : TrialBalanceAnswer;

    /// <summary>The date is the business date: it has not closed, so its postings may not all be there.</summary>
    public sealed record NotClosed(BusinessDate BusinessDate) : TrialBalanceAnswer;
}

/// <summary>
/// The trial balance (CL6 R4 and R5, ADR 0008 points 35, 38 and 39). The ledger keeps no figure for it: each answer is added up from the posting lines.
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
        return await Read(context.LedgerCurrencies, context.GlAccounts, context.PostingLines, cancellationToken);
    }

    /// <summary>
    /// The trial balance as the books stood at the close of a business date: of the ledger currencies that were kept and the GL accounts
    /// that were opened by then, over the lines of the postings that were booked by then. It is the same whenever it is asked for: nothing
    /// that comes later is dated on a date that has closed.
    /// </summary>
    public Task<TrialBalanceAnswer> AtTheCloseOf(BusinessDate date, CancellationToken cancellationToken) => transactions.Picture<TrialBalanceAnswer>(
        async (picture, token) =>
        {
            await using var context = picture.LedgerContext();
            var states = await context.BusinessDateChanges.Where(row => row.BusinessDate == date).Select(row => row.State).ToListAsync(token);
            if (states.Count == 0)
            {
                return new TrialBalanceAnswer.UnknownBusinessDate();
            }

            return states.Contains(BusinessDateState.Closed)
                ? new TrialBalanceAnswer.Found(await Read(
                    context.LedgerCurrencies.Where(row => row.KeptOn <= date),
                    context.GlAccounts.Where(row => row.OpenedOn <= date),
                    context.PostingLines.Where(line => context.Postings.Any(posting => posting.PostingId == line.PostingId && posting.BookingDate <= date)),
                    token))
                : new TrialBalanceAnswer.NotClosed(date);
        },
        cancellationToken);

    /// <summary>The trial balance as the books stood at the close of a business date, as part of a picture.</summary>
    /// <param name="picture">The module transaction of the picture (CL7 R1).</param>
    /// <param name="date">The business date.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<TrialBalanceAnswer> AtTheCloseOf(ModuleTransaction picture, BusinessDate date, CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    /// <summary>The trial balance of these currencies and these GL accounts, over these lines.</summary>
    private static async Task<TrialBalance> Read(
        IQueryable<LedgerCurrencyRecord> kept, IQueryable<GlAccountRecord> opened, IQueryable<PostingLineRecord> lines, CancellationToken cancellationToken)
    {
        var currencies = await kept.Select(row => row.Currency).ToListAsync(cancellationToken);
        var accounts = await opened.AsNoTracking().ToListAsync(cancellationToken);
        var sums = await lines
            .GroupBy(line => new { line.GlAccountId, line.Side })
            .Select(side => new { side.Key.GlAccountId, side.Key.Side, Sum = side.Sum(line => EF.Property<decimal>(line, "_amount")) })
            .ToDictionaryAsync(side => (side.GlAccountId, side.Side), side => side.Sum, cancellationToken);
        return TrialBalance.Of(currencies.Select(currency => CurrencyTrialBalance.Of(currency, accounts.Where(row => row.Currency == currency).Select(Row))));

        TrialBalanceRow Row(GlAccountRecord row) => new(GlAccountNumber.Of(row.GlAccountNumber), row.Content(), Sum(row, Side.Debit), Sum(row, Side.Credit));
        Money Sum(GlAccountRecord row, Side side) => Money.Of(sums.GetValueOrDefault((row.GlAccountId, side)), row.Currency);
    }
}
