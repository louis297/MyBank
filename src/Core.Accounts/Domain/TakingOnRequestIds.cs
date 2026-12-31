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
}
