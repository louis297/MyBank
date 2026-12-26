using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Domain;

/// <summary>
/// The posting references of interest (PE2 R17, PE6 R13, PE4 R15, ADR 0009 point 27). An account has one interest payment, one tax of it, one accrual, one interest
/// adjustment and one write-off for a business date at most, so no two postings of interest get one reference. None of the forms is one that an operator's reference can have.
/// </summary>
public static class InterestReferences
{
    /// <summary>The reference of an interest payment. Throws for an account id of more than 16 digits, which no reference has room for.</summary>
    /// <param name="date">The business date on which it is booked.</param>
    /// <param name="account">The account that is paid.</param>
    public static PostingReference OfAPayment(BusinessDate date, AccountId account) => Of("INT-PAY", date, account);

    /// <summary>The reference of the posting of a page's accruals. Throws as that of an interest payment does.</summary>
    /// <param name="date">The business date whose interest it is.</param>
    /// <param name="lowest">The lowest account id among the accruals that the page writes.</param>
    public static PostingReference OfAPage(BusinessDate date, AccountId lowest) => Of("INT-ACC", date, lowest);

    /// <summary>The reference of the posting of a page's interest adjustments. Throws as that of an interest payment does.</summary>
    /// <param name="date">The business date on which the back-dated lines were booked.</param>
    /// <param name="lowest">The lowest account id among the interest adjustments that the page writes.</param>
    public static PostingReference OfAPageOfAdjustments(BusinessDate date, AccountId lowest) => Of("INT-ADJ", date, lowest);

    /// <summary>The reference of an interest write-off. Throws as that of an interest payment does.</summary>
    /// <param name="date">The business date on which it is booked.</param>
    /// <param name="account">The account whose accrued interest is given up.</param>
    public static PostingReference OfAWriteOff(BusinessDate date, AccountId account) => Of("INT-WOF", date, account);

    /// <summary>The reference of the tax of an interest payment. Throws as that of an interest payment does.</summary>
    /// <param name="date">The business date on which it is booked.</param>
    /// <param name="account">The account that is taxed.</param>
    public static PostingReference OfATax(BusinessDate date, AccountId account) => Of("INT-TAX", date, account);

    private static PostingReference Of(string form, BusinessDate date, AccountId account) => PostingReference.Of($"{form}-{date}-{account}");
}
