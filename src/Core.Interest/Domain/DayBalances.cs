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
    public static IReadOnlyList<DayBalances> OfARun(AccountSumsByValueDate sums, BackDatedLines backDated, BusinessDate first, BusinessDate last)
    {
        ArgumentNullException.ThrowIfNull(sums);
        ArgumentNullException.ThrowIfNull(backDated);
        if (sums.Account != backDated.Account)
        {
            throw new ArgumentException($"The back-dated lines are those of the account {backDated.Account}, and the sums those of the account {sums.Account}.", nameof(backDated));
        }

        if (first > last)
        {
            throw new ArgumentException($"A run of days does not end on {last} when it begins on {first}.", nameof(last));
        }

        var days = new List<DayBalances>();
        var after = AccountBalance.OnAValueDate(sums.UpToTheDate);
        var changed = Money.Zero(after.Currency);
        var (later, late) = (new Queue<ValueDateSums>(sums.Later), new Queue<ValueDateSums>(backDated.ByValueDate));
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            after += UpTo(day, later, after.Currency);
            changed += UpTo(day, late, after.Currency);
            days.Add(new DayBalances(day, after - changed, after));
        }

        return days;
    }

    /// <summary>
    /// Whether the balance as it is of any day is lower than the balance as it was (PE2 R23): on one of the value dates the back-dated lines up to it take more than
    /// they give. An account of which that is so has not earned all that it has accrued.
    /// </summary>
    /// <param name="backDated">The lines of the account that were booked on the business date with an earlier value date.</param>
    public static bool AnyIsLower(BackDatedLines backDated)
    {
        ArgumentNullException.ThrowIfNull(backDated);
        var none = Money.Zero(backDated.ByValueDate[0].Sums.Debits.Currency);
        var changed = none;
        foreach (var its in backDated.ByValueDate)
        {
            changed += AccountBalance.OnAValueDate(its.Sums);
            if (changed < none)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Takes the value dates up to the day off the queue, and gives what their lines raise the balance by.</summary>
    private static Money UpTo(BusinessDate day, Queue<ValueDateSums> byValueDate, Currency currency)
    {
        var raised = Money.Zero(currency);
        while (byValueDate.TryPeek(out var next) && next.ValueDate <= day)
        {
            raised += AccountBalance.OnAValueDate(byValueDate.Dequeue().Sums);
        }

        return raised;
    }
}
