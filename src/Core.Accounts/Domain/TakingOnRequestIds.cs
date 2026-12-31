using System.Globalization;
using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// The request ids of a taking on (MG3 R20), which no operator's request takes. A customer and an account are taken on once, and so each has one.
/// </summary>
public static class TakingOnRequestIds
{
    /// <summary>What each of them begins with.</summary>
    public const string Prefix = "TKO-";

    /// <summary>The request id of a customer that is taken on.</summary>
    public static RequestId OfACustomer(CustomerNumber customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        return RequestId.Of($"{Prefix}C-{customer}");
    }

    /// <summary>
    /// The request id of an account that is taken on. Throws for an account number that makes none: one of more than 29 characters. New Zealand's have 19, and a core
    /// with another rule gets another form.
    /// </summary>
    public static RequestId OfAnAccount(AccountNumber account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return RequestId.Of($"{Prefix}A-{account}");
    }

    /// <summary>The request id of a hold that an account brought.</summary>
    /// <param name="account">The account id that the core gave the account.</param>
    /// <param name="place">The place of the hold among those that it brought, from 1.</param>
    public static RequestId OfAHold(AccountId account, int place)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(place, 1);
        return RequestId.Of(string.Create(CultureInfo.InvariantCulture, $"{PrefixOfTheHoldsOf(account)}{place}"));
    }

    /// <summary>What the request id of each hold begins with that an account brought, up to its place.</summary>
    public static string PrefixOfTheHoldsOf(AccountId account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return $"{Prefix}H-{account}-";
    }

    /// <summary>The request id of the account freeze that an account brought.</summary>
    public static RequestId OfAnAccountFreeze(AccountId account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return RequestId.Of($"{Prefix}F-{account}");
    }
}
