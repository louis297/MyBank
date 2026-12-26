using MyBank.Core.Accounts.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Protection.Domain;

/// <summary>An account of a customer that is not closed, as a view is made of it (PE7 R5, R6).</summary>
/// <param name="Number">Its account number.</param>
/// <param name="Product">Its product, or null for an account that was opened before there were any.</param>
/// <param name="State">Its state.</param>
/// <param name="Balance">Its kept balance, with its sign.</param>
/// <param name="Accrued">Its accrued interest, with its sign. Zero for an account that has had no accrual.</param>
/// <param name="AccruedThrough">The business date of its last accrual, or null when it has had none.</param>
public sealed record AccountToView(AccountNumber Number, ProductCode? Product, AccountState State, Money Balance, UnroundedAmount Accrued, BusinessDate? AccruedThrough);

/// <summary>An account of a view, with what the protection rule says of it.</summary>
public sealed record AccountOfAView(AccountToView Account, DepositOfAnAccount Deposit);

/// <summary>
/// The single customer view of a customer (PE7 R5): its accounts that are not closed, with what the protection rule says of each, the sum of its protected
/// deposits, and the part of that sum within the limit of the scheme and the part above it. It adds up, and compares with the limit that the rule gives: it
/// knows no number of a scheme. It is no entitlement of anyone.
/// </summary>
public sealed record SingleCustomerView
{
    private SingleCustomerView(CustomerNumber number, CustomerKind kind, CustomerName name, IReadOnlyList<AccountOfAView> accounts, int protectedDeposits, Money total, Money limit)
    {
        (Customer, CustomerKind, CustomerName, Accounts, ProtectedDeposits, Total) = (number, kind, name, accounts, protectedDeposits, total);
        Cover = total <= limit ? total : limit;
    }

    public CustomerNumber Customer { get; }

    public CustomerKind CustomerKind { get; }

    public CustomerName CustomerName { get; }

    /// <summary>In the order in which they were given.</summary>
    public IReadOnlyList<AccountOfAView> Accounts { get; }

    /// <summary>How many of the accounts are protected.</summary>
    public int ProtectedDeposits { get; }

    /// <summary>The sum of the amounts of the protected deposits, in the currency of the scheme. Each was rounded by itself.</summary>
    public Money Total { get; }

    /// <summary>The part of the total within the limit: the lesser of the two.</summary>
    public Money Cover { get; }

    /// <summary>The part of the total above the limit.</summary>
    public Money Excess => Total - Cover;

    /// <summary>
    /// Asks the protection rule for the deposit of each account, and adds up. The rule is held to two things, whichever it is: a protected deposit is in the
    /// currency of the scheme, and neither its principal nor its interest is below zero. Throws when it breaks one, and when an account is closed.
    /// </summary>
    /// <param name="number">The customer number.</param>
    /// <param name="kind">What the customer is.</param>
    /// <param name="name">Its name.</param>
    /// <param name="accounts">Its accounts that are not closed.</param>
    /// <param name="rule">The protection rule.</param>
    public static SingleCustomerView Of(CustomerNumber number, CustomerKind kind, CustomerName name, IEnumerable<AccountToView> accounts, IProtectionRule rule)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(rule);
        var (limit, viewed) = (rule.Limit, new List<AccountOfAView>());
        var (protectedDeposits, total) = (0, Money.Zero(limit.Currency));
        foreach (var account in accounts)
        {
            if (account.State == AccountState.Closed)
            {
                throw new ArgumentException("A closed account is in no single customer view.", nameof(accounts));
            }

            var deposit = rule.DepositOf(account.Balance.Currency, account.Balance, account.Accrued);
            if (deposit is DepositOfAnAccount.Protected its)
            {
                Hold(rule, its, limit.Currency);
                (protectedDeposits, total) = (protectedDeposits + 1, total + its.Amount);
            }

            viewed.Add(new AccountOfAView(account, deposit));
        }

        return new SingleCustomerView(number, kind, name, viewed, protectedDeposits, total, limit);
    }

    /// <summary>Holds the rule to its bounds. The fault names the rule and nothing of the account, since it may be logged.</summary>
    private static void Hold(IProtectionRule rule, DepositOfAnAccount.Protected deposit, Currency scheme)
    {
        foreach (var money in new[] { deposit.Principal, deposit.Interest })
        {
            if (!money.Currency.Equals(scheme) || money < Money.Zero(scheme))
            {
                throw new InvalidOperationException($"The protection rule {rule.Word} gave a protected deposit that is in another currency than its limit, or below zero.");
            }
        }
    }
}
