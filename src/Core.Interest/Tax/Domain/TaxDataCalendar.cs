using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>When a tax data record begins to hold (PE4 R12).</summary>
/// <param name="Number">Its number.</param>
/// <param name="HoldsFrom">The business date from which it holds.</param>
public sealed record TaxDataStart(TaxDataNumber Number, BusinessDate HoldsFrom);

/// <summary>How long a tax data record holds, as the records of its customer stand (PE4 R12, R14).</summary>
public abstract record TaxDataSpan
{
    private TaxDataSpan()
    {
    }

    /// <summary>It holds to this date, and another from the day after it.</summary>
    public sealed record HoldsTo(BusinessDate LastDate) : TaxDataSpan;

    /// <summary>Nothing ends it yet.</summary>
    public sealed record NothingEndsIt : TaxDataSpan;

    /// <summary>It holds on no date: this one was written after it, from the same date.</summary>
    public sealed record ReplacedBy(TaxDataNumber Number) : TaxDataSpan;
}

/// <summary>
/// Which tax data record of a customer holds, and when (PE4 R12). Of those that hold from one date the one with the highest number stands, and each other is
/// replaced by the next. One that stands holds from its date to the day before the date of the next that stands.
/// </summary>
public static class TaxDataCalendar
{
    /// <summary>The record that holds on the date, or null when none does: on every date before that of the first.</summary>
    public static TaxDataNumber? HoldingOn(IEnumerable<TaxDataStart> records, BusinessDate date)
    {
        ArgumentNullException.ThrowIfNull(records);
        return records.Where(record => record.HoldsFrom <= date).OrderBy(record => record.HoldsFrom).ThenBy(record => record.Number.Value).LastOrDefault()?.Number;
    }

    /// <summary>The span of each record, by its number.</summary>
    public static IReadOnlyDictionary<TaxDataNumber, TaxDataSpan> Spans(IEnumerable<TaxDataStart> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var inOrder = records.OrderBy(record => record.HoldsFrom).ThenBy(record => record.Number.Value).ToList();
        return inOrder.Select((record, at) => (record, next: at + 1 < inOrder.Count ? inOrder[at + 1] : null))
            .ToDictionary(pair => pair.record.Number, pair => Span(pair.record, pair.next));
    }

    /// <summary>The span of a record, given the one after it in the order of the dates, and of the numbers from one date.</summary>
    private static TaxDataSpan Span(TaxDataStart record, TaxDataStart? next) => next switch
    {
        null => new TaxDataSpan.NothingEndsIt(),
        _ when next.HoldsFrom == record.HoldsFrom => new TaxDataSpan.ReplacedBy(next.Number),
        _ => new TaxDataSpan.HoldsTo(next.HoldsFrom.AddDays(-1)),
    };
}
