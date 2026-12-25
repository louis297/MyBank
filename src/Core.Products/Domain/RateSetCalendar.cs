using MyBank.Primitives;

namespace MyBank.Core.Products.Domain;

/// <summary>When a rate set begins to hold (PE1 R10).</summary>
/// <param name="Number">Its number.</param>
/// <param name="HoldsFrom">The business date from which it holds.</param>
public sealed record RateSetStart(RateSetNumber Number, BusinessDate HoldsFrom);

/// <summary>How long a rate set holds (PE1 R11), as the rate sets of its product stand.</summary>
public abstract record RateSetSpan
{
    private RateSetSpan()
    {
    }

    /// <summary>It holds to this date, and another from the day after it.</summary>
    public sealed record HoldsTo(BusinessDate LastDate) : RateSetSpan;

    /// <summary>Nothing ends it yet.</summary>
    public sealed record NothingEndsIt : RateSetSpan;

    /// <summary>It holds on no date: this one was written after it, from the same date.</summary>
    public sealed record ReplacedBy(RateSetNumber Number) : RateSetSpan;
}

/// <summary>
/// Which rate set of a product holds, and when (PE1 R11). Of those that hold from one date the one with the highest number stands, and
/// each other is replaced by the next. One that stands holds from its date to the day before the date of the next that stands.
/// </summary>
public static class RateSetCalendar
{
    /// <summary>The rate set that holds on the date, or null when none does: on every date before that of the first.</summary>
    public static RateSetNumber? HoldingOn(IEnumerable<RateSetStart> rateSets, BusinessDate date)
    {
        ArgumentNullException.ThrowIfNull(rateSets);
        return rateSets.Where(rateSet => rateSet.HoldsFrom <= date)
            .OrderBy(rateSet => rateSet.HoldsFrom).ThenBy(rateSet => rateSet.Number.Value)
            .LastOrDefault()?.Number;
    }

    /// <summary>The span of each rate set, by its number.</summary>
    public static IReadOnlyDictionary<RateSetNumber, RateSetSpan> Spans(IEnumerable<RateSetStart> rateSets)
    {
        ArgumentNullException.ThrowIfNull(rateSets);
        var inOrder = rateSets.OrderBy(rateSet => rateSet.HoldsFrom).ThenBy(rateSet => rateSet.Number.Value).ToList();
        return inOrder.Select((rateSet, at) => (rateSet, next: at + 1 < inOrder.Count ? inOrder[at + 1] : null))
            .ToDictionary(pair => pair.rateSet.Number, pair => Span(pair.rateSet, pair.next));
    }

    /// <summary>The span of a rate set, given the one after it in the order of the dates, and of the numbers from one date.</summary>
    private static RateSetSpan Span(RateSetStart rateSet, RateSetStart? next) => next switch
    {
        null => new RateSetSpan.NothingEndsIt(),
        _ when next.HoldsFrom == rateSet.HoldsFrom => new RateSetSpan.ReplacedBy(next.Number),
        _ => new RateSetSpan.HoldsTo(next.HoldsFrom.AddDays(-1)),
    };
}
