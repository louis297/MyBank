using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>Money that the run asks the new core to bring to an account, above zero, or to take from it, below zero.</summary>
/// <param name="ValueDate">The date from which it counts.</param>
/// <param name="Amount">The amount, with its sign.</param>
internal sealed record MovementOfARun(BusinessDate ValueDate, decimal Amount);

/// <summary>
/// MG8 R26: what the new core has to pay an account on the payment date when the legacy bank pays it none. It is worked out from the package, from the plans and from
/// the rate of the product, and the core is not asked what it accrued.
/// </summary>
internal static class InterestOfARun
{
    /// <summary>
    /// The interest that the account has earned before the payment date, not rounded: what it brought, and for each date of the run before that one its balance times
    /// the rate of the date over 365.
    /// </summary>
    /// <param name="brought">Its opening accrued interest.</param>
    /// <param name="balance">Its balance at the beginning of the run.</param>
    /// <param name="movements">What came and went in the run.</param>
    /// <param name="rateOn">The rate of its product on a date, in percent a year.</param>
    /// <param name="dates">The dates of the run.</param>
    public static decimal Earned(decimal brought, decimal balance, IReadOnlyList<MovementOfARun> movements, Func<BusinessDate, decimal> rateOn, DatesOfARun dates) =>
        throw new NotImplementedException();
}
