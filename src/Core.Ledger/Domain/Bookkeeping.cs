using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>The rules of bookkeeping (ADR 0008 points 1 to 7 and 17, CL3 R14, R15, R19 and R22, CL7 R5, CL4 R2 and R3).</summary>
public static class Bookkeeping
{
    private const int FewestLines = 2;

    /// <summary>The currencies in which the debits do not add up to the credits, in the order of their codes. None when the lines balance.</summary>
    public static IReadOnlyList<Currency> Unbalanced(IReadOnlyList<PostingLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        // The sums are plain numbers: each line is money, and many lines may add up to more than money holds.
        return
        [
            .. lines
                .GroupBy(line => line.Amount.Currency)
                .Where(group => Sum(group, Side.Debit) != Sum(group, Side.Credit))
                .Select(group => group.Key)
                .OrderBy(currency => currency.Code, StringComparer.Ordinal),
        ];
    }

    /// <summary>The value date of a posting (CL4 R2): the one that was asked for, and the booking date when none was.</summary>
    public static BusinessDate ValueDate(BusinessDate? asked, BusinessDate bookingDate) => asked ?? bookingDate;

    /// <summary>The reason to refuse a value date (CL4 R3), or null when there is none. There is none when no value date was asked for.</summary>
    /// <param name="asked">The value date as asked, or none.</param>
    /// <param name="businessDate">The business date.</param>
    /// <param name="first">The first business date.</param>
    public static RefusalReason? ReasonAgainst(BusinessDate? asked, BusinessDate businessDate, BusinessDate first) => asked switch
    {
        null => null,
        { } date when date > businessDate => new RefusalReason.ValueDateAfterBusinessDate(businessDate),
        { } date when date < first => new RefusalReason.ValueDateBeforeFirstBusinessDate(first),
        _ => null,
    };

    /// <summary>
    /// The first reason to refuse a posting, looked for in the lines alone, then in the value date, and then in the lines against the chart,
    /// or null when there is none.
    /// </summary>
    /// <param name="lines">The lines, in the order of their places.</param>
    /// <param name="valueDate">The value date as asked, or none.</param>
    /// <param name="businessDate">The business date.</param>
    /// <param name="first">The first business date.</param>
    /// <param name="chart">The GL accounts of the chart that the lines name, by their numbers.</param>
    public static RefusalReason? ReasonToRefuse(
        IReadOnlyList<PostingLine> lines,
        BusinessDate? valueDate,
        BusinessDate businessDate,
        BusinessDate first,
        IReadOnlyDictionary<GlAccountNumber, GlAccountContent> chart)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(chart);
        if (lines.Count < FewestLines)
        {
            return new RefusalReason.TooFewLines();
        }

        return Unbalanced(lines) is { Count: > 0 } currencies
            ? new RefusalReason.Unbalanced(currencies)
            : ReasonAgainst(valueDate, businessDate, first)
                ?? lines.Select((line, at) => Against(chart.GetValueOrDefault(line.GlAccount), line, at + 1)).FirstOrDefault(reason => reason is not null);
    }

    /// <summary>
    /// Whether what is asked for has the content of a posting (CL3 R15, CL4 R4): its kind, its value date, and at each place the same GL
    /// account, side, money, and account or none. With no value date asked, that of the posting is its booking date. A line number is no
    /// content.
    /// </summary>
    /// <param name="asked">What is asked for.</param>
    /// <param name="kind">The kind of the posting.</param>
    /// <param name="bookingDate">Its booking date.</param>
    /// <param name="valueDate">Its value date.</param>
    /// <param name="lines">Its lines, in the order of their places.</param>
    public static bool IsSameContent(PostingAsked asked, PostingKind kind, BusinessDate bookingDate, BusinessDate valueDate, IReadOnlyList<PostingLine> lines)
    {
        ArgumentNullException.ThrowIfNull(asked);
        ArgumentNullException.ThrowIfNull(lines);
        return asked.Kind == kind && ValueDate(asked.ValueDate, bookingDate) == valueDate && asked.Lines.Select(Content).SequenceEqual(lines.Select(Content));
    }

    /// <summary>The balance of a GL account (R22): its lines on the side that raises it, less those on the other. It may be below zero.</summary>
    public static Money Balance(GlAccountType type, Money debits, Money credits)
    {
        ArgumentNullException.ThrowIfNull(debits);
        ArgumentNullException.ThrowIfNull(credits);
        return type.RaisedBy() == Side.Debit ? debits - credits : credits - debits;
    }

    /// <summary>
    /// The lines of the reversal of a posting (R19, CL7 R5): each at its place, of the same money against the same GL account, on the other
    /// side, and naming the same account or none, with the line number that is given for its place. Null when the numbers are not for exactly
    /// the places of the lines that name an account.
    /// </summary>
    /// <param name="lines">The lines of the posting, in the order of their places.</param>
    /// <param name="numbers">The line numbers that the lines of the reversal take, by the places of the lines.</param>
    public static IReadOnlyList<PostingLine>? LinesOfAReversal(IReadOnlyList<PostingLine> lines, IReadOnlyDictionary<int, LineNumber> numbers)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(numbers);
        var places = lines.Select((line, at) => (line.Account, Place: at + 1)).Where(line => line.Account is not null).Select(line => line.Place);
        return places.ToHashSet().SetEquals(numbers.Keys)
            ? [.. lines.Select((line, at) => PostingLine.Of(line.GlAccount, line.Side.Other(), line.Amount, line.Account, numbers.GetValueOrDefault(at + 1)))]
            : null;
    }

    private static RefusalReason? Against(GlAccountContent? account, PostingLine line, int place) => account switch
    {
        null => new RefusalReason.UnknownGlAccount(place, line.GlAccount),
        _ when line.Amount.Currency != account.Currency => new RefusalReason.WrongCurrency(place, account.Currency),
        { HasSubledger: false } when line.Account is not null => new RefusalReason.UnexpectedAccount(place),
        { HasSubledger: true } when line.Account is null => new RefusalReason.MissingAccount(place),
        _ => null,
    };

    private static (GlAccountNumber GlAccount, Side Side, Money Amount, AccountId? Account) Content(PostingLine line) =>
        (line.GlAccount, line.Side, line.Amount, line.Account);

    private static decimal Sum(IEnumerable<PostingLine> lines, Side side) => lines.Where(line => line.Side == side).Sum(line => line.Amount.Amount);
}
