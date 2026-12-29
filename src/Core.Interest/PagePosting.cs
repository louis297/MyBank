using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest;

/// <summary>The one posting of a page of accruals or of interest adjustments (PE2 R20, PE6 R14).</summary>
internal static class PagePosting
{
    /// <summary>Makes it, for the close of the date, unless it has no line. Any answer but posted is a fault.</summary>
    public static async Task Book(
        this PostingEngine engine, ModuleTransaction transaction, BusinessDate date, PostingReference reference, IReadOnlyList<PostingLine> lines, CancellationToken cancellationToken)
    {
        if (lines.Count == 0)
        {
            return;
        }

        var asked = new PostingAsked(reference, PostingKind.Accrual, ValueDate: null, AskedBy.Eod, Narrative: null, lines);
        if (await engine.PostForTheClose(transaction, asked, date, cancellationToken) is not PostingOutcome.Posted and var other)
        {
            throw new InvalidOperationException($"The interest of the business date {date} could not be booked under {reference}: {other}.");
        }
    }
}
