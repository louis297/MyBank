using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// A posting line that names an account, as it is read among the lines of that account (CL7 R7), with what its posting says. All of it
/// is the same whenever it is read, so it does not say whether its posting was reversed: the line of the reversal says so.
/// </summary>
/// <param name="LineNumber">Its number among the lines of the account.</param>
/// <param name="Side">Whether it is a debit or a credit.</param>
/// <param name="Amount">Its money.</param>
/// <param name="PostingId">The posting that it is a line of.</param>
/// <param name="Place">Its place among the lines of that posting, from 1. With the posting id it names the line (MG1 R9).</param>
/// <param name="Reference">The reference that the caller gave the posting.</param>
/// <param name="Kind">What the posting says it is.</param>
/// <param name="BookingDate">The business date on which the posting was recorded.</param>
/// <param name="ValueDate">The date from which the posting counts.</param>
/// <param name="RecordedAt">The system time at which the posting was recorded.</param>
/// <param name="Narrative">A text for a person, when the posting has one.</param>
/// <param name="Reverses">The posting that the posting reverses, when it is a reversal.</param>
public sealed record AccountLine(
    LineNumber LineNumber,
    Side Side,
    Money Amount,
    PostingId PostingId,
    int Place,
    PostingReference Reference,
    PostingKind Kind,
    BusinessDate BookingDate,
    BusinessDate ValueDate,
    DateTimeOffset RecordedAt,
    Narrative? Narrative,
    PostingId? Reverses);
