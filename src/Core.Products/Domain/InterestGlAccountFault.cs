namespace MyBank.Core.Products.Domain;

/// <summary>Why a GL account can be neither the interest expense nor the interest payable that a product names it as (PE2 R8).</summary>
public enum InterestGlAccountFault
{
    /// <summary>The chart has no GL account with the number.</summary>
    Unknown = 1,

    /// <summary>It is in another currency than the product.</summary>
    WrongCurrency = 2,

    /// <summary>Accounts stand under it.</summary>
    HasSubledger = 3,

    /// <summary>The interest expense is no expense, or the interest payable no liability.</summary>
    WrongType = 4,
}
