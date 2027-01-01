using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>
/// MG8 R9: the dates of a parallel run: from the day after the package's <c>asAt</c> to a last one, with exactly one first day of a calendar month among them: the
/// payment date, which both cores date the interest of a month.
/// </summary>
internal sealed record DatesOfARun
{
    private DatesOfARun(BusinessDate first, BusinessDate last, BusinessDate paymentDate) => (First, Last, PaymentDate) = (first, last, paymentDate);

    public BusinessDate First { get; }

    public BusinessDate Last { get; }

    /// <summary><c>P</c>.</summary>
    public BusinessDate PaymentDate { get; }

    /// <summary><c>n</c>: the days from the first date to the day before the payment date. The new core accrued them for that payment.</summary>
    public int DaysBeforeThePayment => PaymentDate.ToDateOnly().DayNumber - First.ToDateOnly().DayNumber;

    /// <summary>The dates of a run that goes on from a day as at to a last date. Throws <see cref="RunRefused"/> when a run has no such dates.</summary>
    public static DatesOfARun Of(BusinessDate asAt, BusinessDate last)
    {
        var first = asAt.AddDays(1);
        var payments = new List<BusinessDate>();
        for (var date = first; date <= last; date = date.AddDays(1))
        {
            if (date.ToDateOnly().Day == 1)
            {
                payments.Add(date);
            }
        }

        return payments switch
        {
            [var payment] => new DatesOfARun(first, last, payment),
            [] => throw new RunRefused($"A run from {first} to {last} has no first day of a month, on which both cores pay interest."),
            _ => throw new RunRefused($"A run from {first} to {last} has more than one first day of a month: {string.Join(", ", payments)}. It may have one."),
        };
    }
}
