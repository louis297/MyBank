using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// What an account was taken on with (MG3 R25), as rows say it that are written once. Nothing of it is from the balance row, which has moved since.
/// </summary>
/// <param name="Batch">The batch that brought it.</param>
/// <param name="FirstOpenedOn">The day on which it was first opened, where it was kept before.</param>
/// <param name="UnusedSince">The day since which it was unused there.</param>
/// <param name="Customer">Its customer.</param>
/// <param name="Product">The product that it runs under.</param>
/// <param name="Balance">The money of its opening posting, or null when it has none.</param>
/// <param name="Holds">The holds that it brought, in their order, whether or not they were released since.</param>
/// <param name="Freeze">The account freeze that it brought, whether or not it was lifted since, or null.</param>
public sealed record AccountTakenOnBefore(
    BatchNumber Batch,
    BusinessDate FirstOpenedOn,
    BusinessDate UnusedSince,
    CustomerNumber Customer,
    ProductCode? Product,
    Money? Balance,
    IReadOnlyList<HoldToTakeOn> Holds,
    AccountFreezeToTakeOn? Freeze)
{
    /// <summary>Whether a request brings the same account: when all agree. Who asks is not part of it.</summary>
    /// <param name="batch">The batch of the request.</param>
    /// <param name="account">What the request brings.</param>
    public bool IsWhatIsBrought(BatchNumber batch, AccountToTakeOn account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return (Batch, FirstOpenedOn, UnusedSince, Customer, Product) == (batch, account.FirstOpenedOn, account.UnusedSince, account.Customer, account.Product)
            && (Balance ?? Money.Zero(account.Balance.Currency)) == account.Balance
            && Holds.SequenceEqual(account.Holds)
            && Freeze == account.Freeze;
    }
}
