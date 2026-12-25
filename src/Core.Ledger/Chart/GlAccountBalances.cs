using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Chart;

/// <summary>What the read of the balance of a GL account answers (CL3 R22).</summary>
public abstract record GlAccountBalanceAnswer
{
    private GlAccountBalanceAnswer()
    {
    }

    /// <summary>The GL account and its figures, each in its currency.</summary>
    /// <param name="Account">The GL account.</param>
    /// <param name="Debits">The sum of its debit lines.</param>
    /// <param name="Credits">The sum of its credit lines.</param>
    /// <param name="Balance">The lines on the side that raises it, less those on the other. It may be below zero.</param>
    public sealed record Found(GlAccount Account, Money Debits, Money Credits, Money Balance) : GlAccountBalanceAnswer;

    /// <summary>The chart has no GL account with the number.</summary>
    public sealed record UnknownGlAccount : GlAccountBalanceAnswer;

    /// <summary>The core neither has the date nor has had it.</summary>
    public sealed record UnknownBusinessDate : GlAccountBalanceAnswer;

    /// <summary>The date is the business date: it has not closed, so its postings may not all be there.</summary>
    public sealed record NotClosed(BusinessDate BusinessDate) : GlAccountBalanceAnswer;
}

/// <summary>
/// The balance of a GL account (CL3 R22, ADR 0008 point 38). The ledger keeps no figure for it: each answer is added up from the
/// posting lines, and takes no lock.
/// </summary>
public sealed class GlAccountBalances(ModuleContexts<LedgerDbContext> contexts, ChartReading chart, BusinessDateReading dates)
{
    /// <summary>The balance as the books stand: over every line that has been recorded.</summary>
    public Task<GlAccountBalanceAnswer> AsTheBooksStand(GlAccountNumber number, CancellationToken cancellationToken) =>
        Read(number, closed: null, cancellationToken);

    /// <summary>The same in a picture of the caller, as part of it (PE2 R30).</summary>
    public async Task<GlAccountBalanceAnswer> AsTheBooksStand(ModuleTransaction picture, GlAccountNumber number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(number);
        await using var context = picture.LedgerContext();
        return await context.GlAccounts.AsNoTracking().SingleOrDefaultAsync(row => row.GlAccountNumber == number.Value, cancellationToken) is { } account
            ? Found(account.GlAccount(), await Sums(context, number, closed: null, cancellationToken))
            : new GlAccountBalanceAnswer.UnknownGlAccount();
    }

    /// <summary>
    /// The balance as the books stood at the close of a business date: over the lines of the postings that were booked on or before it.
    /// It is the same whenever it is asked for: no later posting is booked on a date that has closed.
    /// </summary>
    public Task<GlAccountBalanceAnswer> AtTheCloseOf(BusinessDate date, GlAccountNumber number, CancellationToken cancellationToken) =>
        Read(number, date, cancellationToken);

    private async Task<GlAccountBalanceAnswer> Read(GlAccountNumber number, BusinessDate? closed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(number);
        if (await chart.Read(number, cancellationToken) is not { } account)
        {
            return new GlAccountBalanceAnswer.UnknownGlAccount();
        }

        if (closed is { } date)
        {
            switch (await dates.Read(date, cancellationToken))
            {
                case null:
                    return new GlAccountBalanceAnswer.UnknownBusinessDate();
                case { State: not BusinessDateState.Closed }:
                    return new GlAccountBalanceAnswer.NotClosed(date);
                default:
                    break;
            }
        }

        await using var context = contexts.Create();
        return Found(account, await Sums(context, number, closed, cancellationToken));
    }

    private static GlAccountBalanceAnswer.Found Found(GlAccount account, Dictionary<Side, decimal> sums)
    {
        Money Sum(Side side) => Money.Of(sums.GetValueOrDefault(side), account.Content.Currency);
        var (debits, credits) = (Sum(Side.Debit), Sum(Side.Credit));
        return new GlAccountBalanceAnswer.Found(account, debits, credits, Bookkeeping.Balance(account.Content.Type, debits, credits));
    }

    /// <summary>The sum of the lines of each side that has one, in one statement, so that both are of one moment.</summary>
    private static async Task<Dictionary<Side, decimal>> Sums(LedgerDbContext context, GlAccountNumber number, BusinessDate? closed, CancellationToken cancellationToken)
    {
        var lines = context.PostingLines.Where(line => context.GlAccounts.Any(account => account.GlAccountId == line.GlAccountId && account.GlAccountNumber == number.Value));
        if (closed is { } date)
        {
            lines = lines.Where(line => context.Postings.Any(posting => posting.PostingId == line.PostingId && posting.BookingDate <= date));
        }

        return await lines
            .GroupBy(line => line.Side)
            .Select(side => new { side.Key, Sum = side.Sum(line => EF.Property<decimal>(line, "_amount")) })
            .ToDictionaryAsync(side => side.Key, side => side.Sum, cancellationToken);
    }
}
