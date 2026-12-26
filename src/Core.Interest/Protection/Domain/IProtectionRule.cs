using MyBank.Primitives;

namespace MyBank.Core.Interest.Protection.Domain;

/// <summary>
/// The protection rule (PE7 R2): the one piece of code that knows a deposit protection scheme. Nothing else knows the limit of a scheme, the currency that it
/// protects, whether accrued interest counts, how that is rounded, or what a balance below zero counts as. A core has one, which is the one that it is composed
/// with. A rule reads nothing and keeps nothing. It is asked nothing of the customer, of the product or of the state of the account.
/// </summary>
public interface IProtectionRule
{
    /// <summary>The word that a read names the rule by: 1 to 20 letters and digits.</summary>
    string Word { get; }

    /// <summary>Up to how much the scheme protects one depositor. Above zero. Its currency is the currency of the scheme.</summary>
    Money Limit { get; }

    /// <summary>Whether an account is a protected deposit, and what counts of it.</summary>
    /// <param name="currency">The currency of the account.</param>
    /// <param name="balance">Its balance, which may be below zero.</param>
    /// <param name="accrued">Its accrued interest, which may be below zero. The rule rounds it, by a mode that it names.</param>
    DepositOfAnAccount DepositOf(Currency currency, Money balance, UnroundedAmount accrued);
}
