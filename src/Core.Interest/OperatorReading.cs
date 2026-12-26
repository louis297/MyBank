using MyBank.Core.Accounts.Reads;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Primitives;

namespace MyBank.Core.Interest;

/// <summary>What the two use cases that move accrued interest for an operator read alike (PE2 R25, PE6 R20).</summary>
internal static class OperatorReading
{
    /// <summary>The business date, whatever its state, or null when the core has none.</summary>
    public static BusinessDate? DateOf(TakeBusinessDateOutcome took) => took switch
    {
        TakeBusinessDateOutcome.Taken taken => taken.Date,
        TakeBusinessDateOutcome.NotTakingBusiness not => not.Date,
        _ => null,
    };

    /// <summary>The GL accounts of interest of the product of an account that has accrued interest. They never change.</summary>
    public static async Task<InterestGlAccounts> InterestGlAccountsOf(this ProductReading products, Account account, CancellationToken cancellationToken) =>
        (await products.ProductThatPays(account, cancellationToken)).InterestGlAccounts!;

    /// <summary>The product of an account that has accrued interest: it names its GL accounts of interest. Nothing of it ever changes.</summary>
    public static async Task<Product> ProductThatPays(this ProductReading products, Account account, CancellationToken cancellationToken) =>
        account.Product is { } code && await products.Read(code, cancellationToken) is { Product: { InterestGlAccounts: not null } its }
            ? its
            : throw new InvalidOperationException($"The account {account.Number} has accrued interest, and no product that names the GL accounts of its interest.");
}
