using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Chart;

/// <summary>The lines of a GL account whose postings are of one kind, added up (PE4 R7).</summary>
/// <param name="Account">The GL account.</param>
/// <param name="Debits">The sum of its debit lines, in its currency.</param>
/// <param name="Credits">The sum of its credit lines.</param>
public sealed record LinesOfAKind(GlAccount Account, Money Debits, Money Credits);

/// <summary>
/// The read of the lines of a GL account of one posting kind (PE4 R7, ADR 0008 points 10 and 39). The ledger keeps no figure for it: each answer is added
/// up from the posting lines, in one statement, and takes no lock. For a run of dates that have all closed the answer never changes.
/// </summary>
public sealed class LinesOfAKindReading(ModuleContexts<LedgerDbContext> contexts)
{
    /// <summary>The sums of the lines of the kind, or null when the chart has no GL account with the number.</summary>
    /// <param name="number">The GL account.</param>
    /// <param name="kind">The kind of the postings whose lines are added up.</param>
    /// <param name="booked">The first and the last booking date of those postings, both included, or null for every one that has been recorded.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<LinesOfAKind?> Read(GlAccountNumber number, PostingKind kind, (BusinessDate First, BusinessDate Last)? booked, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await Read(context, number, kind, booked, cancellationToken);
    }

    /// <summary>The same in a picture of the caller, as part of it.</summary>
    public async Task<LinesOfAKind?> Read(
        ModuleTransaction picture, GlAccountNumber number, PostingKind kind, (BusinessDate First, BusinessDate Last)? booked, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        await using var context = picture.LedgerContext();
        return await Read(context, number, kind, booked, cancellationToken);
    }

    /// <summary>The GL account with its sums, in one statement, so that all are of one moment.</summary>
    private static async Task<LinesOfAKind?> Read(
        LedgerDbContext context, GlAccountNumber number, PostingKind kind, (BusinessDate First, BusinessDate Last)? booked, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(number);
        if (booked is { } dates && dates.First > dates.Last)
        {
            throw new ArgumentException("The first date is not after the last.", nameof(booked));
        }

        var postings = context.Postings.Where(posting => posting.PostingKind == kind);
        if (booked is { First: var first, Last: var last })
        {
            postings = postings.Where(posting => posting.BookingDate >= first && posting.BookingDate <= last);
        }

        var lines = context.PostingLines.Where(line => postings.Any(posting => posting.PostingId == line.PostingId));
        var its = await context.GlAccounts.AsNoTracking()
            .Where(account => account.GlAccountNumber == number.Value)
            .Select(account => new
            {
                Account = account,
                Debits = lines.Where(line => line.GlAccountId == account.GlAccountId && line.Side == Side.Debit).Sum(line => EF.Property<decimal>(line, "_amount")),
                Credits = lines.Where(line => line.GlAccountId == account.GlAccountId && line.Side == Side.Credit).Sum(line => EF.Property<decimal>(line, "_amount")),
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (its is null)
        {
            return null;
        }

        var glAccount = its.Account.GlAccount();
        return new LinesOfAKind(glAccount, Money.Of(its.Debits, glAccount.Content.Currency), Money.Of(its.Credits, glAccount.Content.Currency));
    }
}
