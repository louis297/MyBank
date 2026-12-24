using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Postings;

/// <summary>The rows of a posting as the ledger's own types.</summary>
internal static class PostingRows
{
    /// <summary>The lines of a posting, in the order of their places.</summary>
    public static async Task<List<PostingLine>> LinesOf(this LedgerDbContext context, long postingId, CancellationToken cancellationToken)
    {
        var rows = await context.PostingLines.AsNoTracking()
            .Where(line => line.PostingId == postingId)
            .Join(context.GlAccounts.AsNoTracking(), line => line.GlAccountId, account => account.GlAccountId, (line, account) => new { Line = line, account.GlAccountNumber })
            .OrderBy(row => row.Line.Place)
            .ToListAsync(cancellationToken);
        return rows.ConvertAll(row => PostingLine.Of(
            GlAccountNumber.Of(row.GlAccountNumber),
            row.Line.Side,
            row.Line.Amount,
            row.Line.AccountId is { } account ? AccountId.Of(account) : null,
            row.Line.LineNumber is { } number ? LineNumber.Of(number) : null));
    }
}
