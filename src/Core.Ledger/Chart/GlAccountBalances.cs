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
        throw new NotImplementedException($"{contexts} {chart} {dates}");

    /// <summary>
    /// The balance as the books stood at the close of a business date: over the lines of the postings that were booked on or before it.
    /// It is the same whenever it is asked for: no later posting is booked on a date that has closed.
    /// </summary>
    public Task<GlAccountBalanceAnswer> AtTheCloseOf(BusinessDate date, GlAccountNumber number, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{contexts} {chart} {dates}");
}
