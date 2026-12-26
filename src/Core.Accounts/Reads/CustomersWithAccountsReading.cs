using MyBank.Core.Accounts.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Reads;

/// <summary>A customer with its accounts (PE7 R1).</summary>
/// <param name="Number">Its customer number.</param>
/// <param name="Kind">Its kind.</param>
/// <param name="Name">Its name.</param>
/// <param name="Accounts">Every account of it, also one that is closed, in the ascending order of their ids.</param>
public sealed record CustomerWithAccounts(CustomerNumber Number, CustomerKind Kind, CustomerName Name, IReadOnlyList<AccountWithProduct> Accounts);

/// <summary>
/// The reads of the customers with their accounts (PE7 R1): of one, and of the customers after a customer number, in pages. The caller gives its picture, so
/// that the customers, their accounts and the balances are of one moment. They take no lock and change nothing, and are answered whatever the state of the
/// business date.
/// </summary>
public sealed class CustomersWithAccountsReading
{
    /// <summary>The largest size of a page.</summary>
    public const int LargestPage = 100;

    /// <summary>The customer with its accounts, or null when none has the number.</summary>
    /// <param name="picture">The picture of the caller.</param>
    /// <param name="customer">The customer number.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<CustomerWithAccounts?> Read(ModuleTransaction picture, CustomerNumber customer, CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        return null;
    }

    /// <summary>The customers after a customer number, in the ascending order of the numbers. Fewer than the size means that there are no more.</summary>
    /// <param name="picture">The picture of the caller.</param>
    /// <param name="after">The customer number to read after. No customer has to have it.</param>
    /// <param name="size">How many are given at most, from 1 to <see cref="LargestPage"/>.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<CustomerWithAccounts>> Read(ModuleTransaction picture, CustomerNumber after, int size, CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        return [];
    }
}
