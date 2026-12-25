using MyBank.Primitives;

namespace MyBank.Core.Interest.Domain;

/// <summary>When interest is due (PE2 R16, ADR 0009 point 22): on the first day of a calendar month. No product and no setting says otherwise.</summary>
public static class InterestDue
{
    /// <summary>Whether the interest that has accrued is paid on the date.</summary>
    public static bool On(BusinessDate date) => throw new NotImplementedException();
}
