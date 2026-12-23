using MyBank.Primitives;

namespace MyBank.Channels.Domain;

/// <summary>
/// One business date that has ended for a feed (CH8 R9): the statement id, the two sequence numbers between which the
/// date's entries lie, the statement balance at each, and the system time at which the date was ended.
/// </summary>
public sealed record StatementDay(
    BusinessDate Date,
    string StatementId,
    long AfterSequenceNumber,
    long LastSequenceNumber,
    Money OpeningBalance,
    Money ClosingBalance,
    DateTimeOffset EndedAt);

/// <summary>A cut of a feed: a sequence number at which one date ends and the next begins, and the statement balance there.</summary>
public sealed record FeedCut(long SequenceNumber, Money Balance)
{
    /// <summary>The cut before the first entry of a feed.</summary>
    public static FeedCut Start(Currency currency) => new(0, Money.Zero(currency));
}

/// <summary>What ending dates looks at of an entry (CH8 R15). Its value date is not looked at.</summary>
public sealed record DatedEntry(long SequenceNumber, BusinessDate BookingDate, Money StatementBalance);

/// <summary>The statement days to write, in the order of their dates, and the first date that has not ended.</summary>
public sealed record EndedDates(IReadOnlyList<StatementDay> Days, BusinessDate NextStatementDate);

/// <summary>Where a feed's business dates end (CH8 R11, R14 and R15). It is given values and gives values back.</summary>
public static class StatementDates
{
    /// <summary>
    /// The date of a feed's first statement (R11): the booking date of its first entry when that date has ended, and
    /// otherwise the business date that is open.
    /// </summary>
    public static BusinessDate First(BusinessDate? firstBookingDate, BusinessDate businessDate) =>
        firstBookingDate is { } first && first < businessDate ? first : businessDate;

    /// <summary>Ends every date of the feed before the business date.</summary>
    /// <param name="next">The feed's next statement date, or none when no check has given it one.</param>
    /// <param name="businessDate">The backend's business date.</param>
    /// <param name="lastCut">Where the last date that ended ends in the feed, or its start.</param>
    /// <param name="after">The entries after the last cut, in the order of the feed.</param>
    /// <param name="newStatementId">Gives a new statement id for each date.</param>
    /// <param name="endedAt">The system time, the same for every date.</param>
    public static EndedDates End(
        BusinessDate? next, BusinessDate businessDate, FeedCut lastCut, IReadOnlyList<DatedEntry> after, Func<string> newStatementId, DateTimeOffset endedAt)
    {
        var days = new List<StatementDay>();
        var cut = lastCut;
        var taken = 0;
        var date = next ?? First(after.Count == 0 ? null : after[0].BookingDate, businessDate);
        for (; date < businessDate; date = date.AddDays(1))
        {
            var before = cut;
            for (; taken < after.Count && after[taken].BookingDate <= date; taken++)
            {
                cut = new FeedCut(after[taken].SequenceNumber, after[taken].StatementBalance);
            }

            days.Add(new StatementDay(date, newStatementId(), before.SequenceNumber, cut.SequenceNumber, before.Balance, cut.Balance, endedAt));
        }

        return new EndedDates(days, date);
    }
}
