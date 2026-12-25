using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Products.Reads;
using MyBank.Platform;

namespace MyBank.Core.Interest.Comparisons;

/// <summary>The comparison of interest (PE2 R30), of the books at one moment.</summary>
/// <param name="GlAccounts">Each GL account that a product names as its interest payable, in the order of the GL account numbers.</param>
/// <param name="DifferingAccounts">The number of the accounts, not closed, whose accrued interest is not the sum of their accruals since their last interest payment.</param>
/// <param name="DifferingAccountNumbers">Their account numbers, in the order of the account ids, <see cref="AtMost"/> at most.</param>
public sealed record InterestComparison(IReadOnlyList<GlAccountInterest> GlAccounts, int DifferingAccounts, IReadOnlyList<AccountNumber> DifferingAccountNumbers)
{
    /// <summary>How many of the accounts that differ are given at most.</summary>
    public const int AtMost = 100;

    /// <summary>Whether every GL account agrees and no account differs.</summary>
    public bool Agrees => DifferingAccounts == 0 && GlAccounts.All(account => account.Agrees);
}

/// <summary>
/// The comparison of what the GL owes as interest with what the accounts have accrued (PE2 R30, ADR 0009 point 43). It takes no lock and changes nothing, and is
/// answered whatever the state of the business date. What it needs of the other core projects it reads through them, in the same picture as its own tables.
/// </summary>
public sealed class InterestComparing(ModuleTransactions transactions, ProductReading products, AccountsWithProductsReading accounts, GlAccountBalances balances)
{
    /// <summary>The comparison, in one picture.</summary>
    public Task<InterestComparison> Compare(CancellationToken cancellationToken) => throw new NotImplementedException($"{transactions} {products} {accounts} {balances}");
}
