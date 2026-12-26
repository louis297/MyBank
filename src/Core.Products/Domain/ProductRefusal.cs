using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Products.Domain;

/// <summary>Why a use case of the products refuses (PE1 R7 and R12): a reason of the bank's business. A refusal writes nothing.</summary>
public abstract record ProductRefusal
{
    private ProductRefusal(string word) => Word = word;

    /// <summary>The word for it, in a log entry and on the wire.</summary>
    public string Word { get; }

    /// <summary>The core knows no day count of the word.</summary>
    public sealed record UnknownDayCount() : ProductRefusal("unknownDayCount");

    /// <summary>The chart has no GL account with the number.</summary>
    public sealed record UnknownGlAccount() : ProductRefusal("unknownGlAccount");

    /// <summary>The GL account has no subledger, so no account stands under it.</summary>
    public sealed record NoSubledger() : ProductRefusal("noSubledger");

    /// <summary>Another currency was named than this one: that of the GL account for an opening, and that of the product for a change of its rates.</summary>
    public sealed record WrongCurrency(Currency Currency) : ProductRefusal("wrongCurrency");

    /// <summary>A GL account that the product was to name for its interest cannot be one of its two (PE2 R8).</summary>
    public sealed record InterestGlAccount(GlAccountNumber GlAccount, InterestGlAccountFault Found) : ProductRefusal("interestGlAccount");

    /// <summary>The GL account that the product was to name for the tax on its interest cannot be its tax payable (PE4 R4).</summary>
    public sealed record TaxGlAccount(GlAccountNumber GlAccount, InterestGlAccountFault Found) : ProductRefusal("taxGlAccount");

    /// <summary>No product has the product code.</summary>
    public sealed record UnknownProduct() : ProductRefusal("unknownProduct");

    /// <summary>The product pays none, and has no rates to change.</summary>
    public sealed record PaysNoInterest() : ProductRefusal("paysNoInterest");

    /// <summary>The rates were to hold from this business date, which is that of the core, or from an earlier one.</summary>
    public sealed record NotAfterBusinessDate(BusinessDate BusinessDate) : ProductRefusal("notAfterBusinessDate");
}
