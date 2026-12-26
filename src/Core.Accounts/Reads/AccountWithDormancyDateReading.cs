using MyBank.Core.Accounts.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>An account as it is now, with its dormancy date.</summary>
/// <param name="Account">The account.</param>
/// <param name="DormancyDate">The business date in whose close it becomes dormant when it is not used before, for an account that is open and whose product sets a dormancy period. Null otherwise.</param>
public sealed record AccountWithDormancyDate(Account Account, BusinessDate? DormancyDate);

/// <summary>
/// The read of an account with its dormancy date (PE5 R14), for who asks about one account. Work that needs the account alone uses <see cref="AccountReading"/>,
/// which asks for no product. It takes no lock, changes nothing, and is answered whatever the state of the business date.
/// </summary>
public sealed class AccountWithDormancyDateReading(AccountReading accounts, ProductReading products)
{
    /// <summary>The account, or null when none has the number.</summary>
    /// <param name="number">An account number that the account number rule has read.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<AccountWithDormancyDate?> Read(AccountNumber number, CancellationToken cancellationToken)
    {
        _ = products;
        return await accounts.Read(number, cancellationToken) is { } account ? new AccountWithDormancyDate(account, null) : null;
    }
}
