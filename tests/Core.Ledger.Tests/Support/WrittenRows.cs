using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Ledger.Tests.Support;

/// <summary>Rows that a test writes itself, as the owner login, past the ledger, which would write none of them. Only into a fresh database (CL6 R18).</summary>
public static class WrittenRows
{
    /// <summary>Writes a posting with these lines, whatever they are, and gives its id.</summary>
    /// <param name="database">A fresh database.</param>
    /// <param name="bookingDate">Its booking date, which is its value date too.</param>
    /// <param name="lines">The lines, in the order of their places.</param>
    public static async Task<PostingId> WritePosting(this TestDatabase database, BusinessDate bookingDate, params PostingLine[] lines)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(lines);
        var id = (long)(await Scalar(
            database.Owner,
            "INSERT INTO core.Posting (PostingReference, PostingKind, BookingDate, ValueDate, RecordedAt, AskedBy) OUTPUT INSERTED.PostingId " +
            $"VALUES (N'{LedgerFixtures.PostingReference()}', N'movement', '{bookingDate}', '{bookingDate}', '2027-03-01T02:00:00+00:00', N'test')"))!;
        foreach (var (line, place) in lines.Select((line, at) => (line, at + 1)))
        {
            await Scalar(
                database.Owner,
                "INSERT INTO core.PostingLine (PostingId, Place, GlAccountId, Side, Amount, Currency, HasSubledger, AccountId, LineNumber) " +
                FormattableString.Invariant($"SELECT {id}, {place}, GlAccountId, N'{StoreWords.Of(line.Side)}', {line.Amount.Amount}, Currency, HasSubledger, ") +
                $"{line.Account?.ToString() ?? "NULL"}, {line.LineNumber?.ToString() ?? "NULL"} FROM core.GlAccount WHERE GlAccountNumber = N'{line.GlAccount}'");
        }

        return PostingId.Of(id);
    }

    /// <summary>Removes such a posting, so that the books are as they were.</summary>
    public static async Task RemovePosting(this TestDatabase database, PostingId posting)
    {
        ArgumentNullException.ThrowIfNull(database);
        await Scalar(database.Owner, $"DELETE FROM core.PostingLine WHERE PostingId = {posting}; DELETE FROM core.Posting WHERE PostingId = {posting}");
    }
}
