using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>A GL account that has a subledger, and the accounts that stand under it (CL6 R7). The two sums are added up from two tables.</summary>
/// <param name="GlAccount">The GL account number.</param>
/// <param name="Accounts">The number of the accounts that stand under it.</param>
/// <param name="KeptBalances">The sum of the kept balances of those accounts, in the currency of the GL account.</param>
/// <param name="GlBalance">The balance of the GL account, from its posting lines.</param>
public sealed record GlAccountComparison(GlAccountNumber GlAccount, int Accounts, Money KeptBalances, Money GlBalance)
{
    public Currency Currency => GlBalance.Currency;

    /// <summary>The kept balances less the GL balance.</summary>
    public Money Difference => throw new NotImplementedException();

    /// <summary>Whether the difference is zero. There is no tolerance.</summary>
    public bool Agrees => throw new NotImplementedException();
}
