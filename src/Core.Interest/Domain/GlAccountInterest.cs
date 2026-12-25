using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Domain;

/// <summary>An interest payable of the GL, and what the accounts whose products name it have accrued (PE2 R30). The two figures are of two tables.</summary>
/// <param name="GlAccount">The GL account number.</param>
/// <param name="GlBalance">The balance of the GL account as the books stand, from its posting lines.</param>
/// <param name="AccruedInterest">The sum of the accrued interest of those accounts, each rounded by itself.</param>
public sealed record GlAccountInterest(GlAccountNumber GlAccount, Money GlBalance, Money AccruedInterest)
{
    /// <summary>The GL balance less the accrued interest.</summary>
    public Money Difference => GlBalance - AccruedInterest;

    /// <summary>Whether the difference is zero. There is no tolerance.</summary>
    public bool Agrees => Difference == Money.Zero(GlBalance.Currency);

    /// <summary>The comparison of one GL account.</summary>
    /// <param name="glAccount">The GL account number.</param>
    /// <param name="glBalance">Its balance.</param>
    /// <param name="accrued">The accrued interest of each of its accounts, not rounded.</param>
    public static GlAccountInterest Of(GlAccountNumber glAccount, Money glBalance, IEnumerable<UnroundedAmount> accrued) =>
        new(glAccount, glBalance, accrued.Aggregate(Money.Zero(glBalance.Currency), (sum, its) => sum + AccruedMoney.Rounded(its)));
}
