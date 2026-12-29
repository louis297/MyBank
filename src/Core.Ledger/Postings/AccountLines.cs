using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;

namespace MyBank.Core.Ledger.Postings;

/// <summary>
/// The read of the lines of an account (CL7 R7). It reads in the transaction that it is given, so that in a picture it is part of the
/// picture. It takes no lock and changes nothing.
/// </summary>
public sealed class AccountLines
{
    /// <summary>
    /// The lines that name the account and have a line number above the one given, the lowest first. It does not ask whether the account
    /// exists: for an id that no line names it gives no line.
    /// </summary>
    /// <param name="transaction">The module transaction to read in.</param>
    /// <param name="account">The account.</param>
    /// <param name="after">The line number to read after, 0 or above.</param>
    /// <param name="atMost">How many lines to give at most, 1 or above.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<AccountLine>> Read(ModuleTransaction transaction, AccountId account, long after, int atMost, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentOutOfRangeException.ThrowIfNegative(after);
        ArgumentOutOfRangeException.ThrowIfLessThan(atMost, 1);
        await using var context = transaction.LedgerContext();
        var rows = await context.PostingLines.AsNoTracking()
            .Where(line => line.AccountId == account.Value && line.LineNumber > after)
            .OrderBy(line => line.LineNumber)
            .Take(atMost)
            .Join(context.Postings.AsNoTracking(), line => line.PostingId, posting => posting.PostingId, (line, posting) => new { Line = line, Posting = posting })
            .OrderBy(row => row.Line.LineNumber)
            .ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new AccountLine(
            LineNumber.Of(row.Line.LineNumber!.Value),
            row.Line.Side,
            row.Line.Amount,
            PostingId.Of(row.Posting.PostingId),
            row.Line.Place,
            PostingReference.Of(row.Posting.PostingReference),
            row.Posting.PostingKind,
            row.Posting.BookingDate,
            row.Posting.ValueDate,
            row.Posting.RecordedAt,
            row.Posting.Narrative is { } narrative ? Narrative.Of(narrative) : null,
            row.Posting.ReversesPostingId is { } reversed ? PostingId.Of(reversed) : null));
    }
}
