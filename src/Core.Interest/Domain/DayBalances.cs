using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Domain;

/// <summary>
/// The two balances of one day of an account, as a business date that is closing finds them (PE6 R9, ADR 0008 point 35). Each is the balance on the value date
/// that is the day, and may be below zero.
/// </summary>
/// <param name="Day">The day, which is before the business date.</param>
/// <param name="Before">The balance as it was: as the books stood when the business date before closed.</param>
/// <param name="After">The balance as it is: as the books stand.</param>
public sealed record DayBalances(BusinessDate Day, Money Before, Money After)
{
    /// <summary>
    /// The two balances of each day of a run, in the order of the days. As it is, a balance is what the lines up to the day add up to. As it was, it is that less
    /// what the back-dated lines up to the day add up to. The value dates are gone through once.
    /// </summary>
    /// <param name="sums">The sums of the account up to a value date before the first day, and those of each later value date.</param>
    /// <param name="backDated">The lines of the account that were booked on the business date with an earlier value date.</param>
    /// <param name="first">The first day.</param>
    /// <param name="last">The last day, which is not before the first.</param>
    public static IReadOnlyList<DayBalances> OfARun(AccountSumsByValueDate sums, BackDatedLines backDated, BusinessDate first, BusinessDate last) =>
        throw new NotImplementedException();
}
