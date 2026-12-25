using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Core.Products.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Reads;

/// <summary>The interest of an account (PE2 R27).</summary>
/// <param name="Number">Its account number.</param>
/// <param name="Product">Its product, or null for an account that was opened before there were any.</param>
/// <param name="Accrued">Its accrued interest: what has accrued since its last interest payment. Zero for an account that has had no accrual.</param>
/// <param name="Rounded">What that rounds to, which is what an interest payment would pay now, when it is above zero.</param>
/// <param name="AccruedThrough">The business date of its last accrual, or null when it has had none.</param>
public sealed record AccountInterest(AccountNumber Number, ProductCode? Product, UnroundedAmount Accrued, Money Rounded, BusinessDate? AccruedThrough);

/// <summary>The read of the interest of an account (PE2 R27). It takes no lock, changes nothing, and is answered whatever the state of the business date.</summary>
public sealed class InterestReading(ModuleContexts<InterestDbContext> contexts, AccountReading accounts)
{
    /// <summary>The interest of the account, or null when none has the number.</summary>
    /// <param name="account">An account number that the account number rule has read.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<AccountInterest?> Read(AccountNumber account, CancellationToken cancellationToken) => throw new NotImplementedException($"{contexts} {accounts}");
}
