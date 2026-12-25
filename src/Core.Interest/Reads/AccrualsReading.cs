using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Core.Products.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Reads;

/// <summary>An accrual (PE2 R18): the interest of an account for one business date.</summary>
/// <param name="Date">The business date whose interest it is.</param>
/// <param name="Amount">The day's interest.</param>
/// <param name="Balance">The balance that it was worked out from.</param>
/// <param name="RateSet">The number of the rate set of the account's product that held on the date.</param>
public sealed record Accrual(BusinessDate Date, UnroundedAmount Amount, Money Balance, RateSetNumber RateSet);

/// <summary>A page of the accruals of an account (PE2 R28).</summary>
/// <param name="Number">Its account number.</param>
/// <param name="Accruals">The accruals, in the order of their dates.</param>
/// <param name="More">Whether the account has one of a later date than the last of the page.</param>
public sealed record AccrualPage(AccountNumber Number, IReadOnlyList<Accrual> Accruals, bool More);

/// <summary>The read of the accruals of an account, in pages (PE2 R28). It takes no lock, changes nothing, and is answered whatever the state of the business date.</summary>
public sealed class AccrualsReading(ModuleContexts<InterestDbContext> contexts, AccountReading accounts)
{
    /// <summary>The accruals of the account from a business date on, 100 at most, or null when no account has the number.</summary>
    /// <param name="account">An account number that the account number rule has read.</param>
    /// <param name="from">The first date whose accrual is given. It need not be one that the core has had.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<AccrualPage?> Read(AccountNumber account, BusinessDate from, CancellationToken cancellationToken) => throw new NotImplementedException($"{contexts} {accounts}");
}
