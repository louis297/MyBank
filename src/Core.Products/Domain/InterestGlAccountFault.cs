namespace MyBank.Core.Products.Domain;

/// <summary>Why a GL account cannot be the interest expense, the interest payable (PE2 R8) or the tax payable (PE4 R4) that a product names it as.</summary>
public enum InterestGlAccountFault
{
    /// <summary>The chart has no GL account with the number.</summary>
    Unknown = 1,

    /// <summary>It is in another currency than the product.</summary>
    WrongCurrency = 2,

    /// <summary>Accounts stand under it.</summary>
    HasSubledger = 3,

    /// <summary>The interest expense is no expense, or the interest payable or the tax payable no liability.</summary>
    WrongType = 4,

    /// <summary>The interest payable is the tax payable of another product, or the tax payable is the interest payable of another. A GL account has one of the two roles (PE1 R7).</summary>
    OtherRole = 5,
}
