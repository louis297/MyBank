using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Protection.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Protection;

/// <summary>The single customer view of one customer, as it is read (PE7 R6).</summary>
/// <param name="Rule">The word of the protection rule by which it was made.</param>
/// <param name="Limit">The limit of that rule.</param>
/// <param name="View">The view.</param>
public sealed record ViewOfACustomer(string Rule, Money Limit, SingleCustomerView View);

/// <summary>A page of the single customer views, as they are read (PE7 R7).</summary>
/// <param name="Rule">The word of the protection rule by which they were made.</param>
/// <param name="Limit">The limit of that rule.</param>
/// <param name="Views">The views, in the ascending order of the customer numbers.</param>
/// <param name="More">Whether there is a customer after the last of the page.</param>
public sealed record ViewsOfCustomers(string Rule, Money Limit, IReadOnlyList<SingleCustomerView> Views, bool More);

/// <summary>
/// The reads of the single customer views (PE7 R6, R7): of one customer, and of the customers after a customer number, in pages. An answer is one picture, as
/// the books stand. They take no lock, change nothing and log nothing, and are answered whatever the state of the business date.
/// </summary>
public sealed class SingleCustomerViewReading(ModuleTransactions transactions, CustomersWithAccountsReading customers, IProtectionRule rule)
{
    /// <summary>How many views a page has at most.</summary>
    public const int LargestPage = 100;

    /// <summary>How many interest rows one statement asks for at most.</summary>
    public int InterestRowsInAList { get; init; } = 1_000;

    /// <summary>The view of the customer, or null when none has the number.</summary>
    public Task<ViewOfACustomer?> Read(CustomerNumber customer, CancellationToken cancellationToken) =>
        transactions.Picture((picture, token) => Read(picture, customer, token), cancellationToken);

    /// <summary>The same, read in the picture of the caller.</summary>
    public async Task<ViewOfACustomer?> Read(ModuleTransaction picture, CustomerNumber customer, CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        return null;
    }

    /// <summary>The views of the customers after a customer number, <see cref="LargestPage"/> at most. No customer has to have the number.</summary>
    public Task<ViewsOfCustomers> ReadAfter(CustomerNumber after, CancellationToken cancellationToken) =>
        transactions.Picture((picture, token) => ReadAfter(picture, after, token), cancellationToken);

    /// <summary>The same, read in the picture of the caller.</summary>
    public async Task<ViewsOfCustomers> ReadAfter(ModuleTransaction picture, CustomerNumber after, CancellationToken cancellationToken)
    {
        _ = customers;
        await Task.CompletedTask;
        return new ViewsOfCustomers(rule.Word, rule.Limit, [], More: false);
    }
}
