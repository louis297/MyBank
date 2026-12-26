using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Products.Store;

/// <summary>One row of <c>core.Product</c> (PE1 R6). Never changed: what changes of a product is its rates, and each change is a row beside it.</summary>
public sealed class ProductRecord
{
    public required string ProductCode { get; set; }

    public required string Name { get; set; }

    /// <summary>The currency, which a foreign key keeps the currency of the GL account.</summary>
    public required Currency Currency { get; set; }

    /// <summary>The GL account that the accounts of the product stand under.</summary>
    public required string GlAccountNumber { get; set; }

    /// <summary>Always true. It is there for the foreign key: a product stands only under a GL account that has a subledger.</summary>
    public bool HasSubledger { get; set; } = true;

    public required bool PaysInterest { get; set; }

    /// <summary>The word of the day count. There exactly when the product pays interest.</summary>
    public string? DayCount { get; set; }

    /// <summary>The GL account of its interest expense (PE2 R8). It and the next two are there together, and only when the product pays interest.</summary>
    public string? InterestExpenseGlAccountNumber { get; set; }

    /// <summary>The GL account of its interest payable.</summary>
    public string? InterestPayableGlAccountNumber { get; set; }

    /// <summary>Always false when it is there. It is there for the foreign keys: no account stands under a GL account of interest or of tax.</summary>
    public bool? InterestHasSubledger { get; set; }

    /// <summary>The GL account of its tax payable (PE4 R4). There only beside the two of interest, and not for a product that was opened before tax was withheld.</summary>
    public string? TaxPayableGlAccountNumber { get; set; }

    /// <summary>The dormancy period, in business dates (PE5 R4). None for a product that sets none.</summary>
    public int? DormancyPeriodDays { get; set; }

    /// <summary>The business date on which it was opened.</summary>
    public required BusinessDate OpenedOn { get; set; }

    public required string OpenedBy { get; set; }

    public required DateTimeOffset OpenedAt { get; set; }
}

/// <summary>One row of <c>core.RateSet</c> (PE1 R10): the rates of a product from a business date on. Never changed, also when another replaces it.</summary>
public sealed class RateSetRecord
{
    public required string ProductCode { get; set; }

    /// <summary>Its number, from 1 for each product, in the order in which they were written.</summary>
    public required int RateSetNumber { get; set; }

    /// <summary>The currency of the product, for the foreign keys.</summary>
    public required Currency Currency { get; set; }

    /// <summary>Always true. It is there for the foreign key: a product that pays none has no rate set.</summary>
    public bool PaysInterest { get; set; } = true;

    /// <summary>The business date from which it holds.</summary>
    public required BusinessDate HoldsFrom { get; set; }

    /// <summary>The business date on which it was written.</summary>
    public required BusinessDate SetOn { get; set; }

    public required string SetBy { get; set; }

    public required DateTimeOffset SetAt { get; set; }

    /// <summary>The request id of the change. None for the first rate set, which the opening of the product wrote.</summary>
    public string? RequestId { get; set; }
}

/// <summary>One row of <c>core.RateTier</c> (PE1 R10): a tier of a rate set, written once with it.</summary>
public sealed class RateTierRecord
{
    private decimal _fromAmount;

    public required string ProductCode { get; set; }

    public required int RateSetNumber { get; set; }

    /// <summary>Its place in its rate set, from 1 to 10.</summary>
    public required int Place { get; set; }

    /// <summary>The currency of its amount, which a foreign key keeps the currency of the rate set.</summary>
    public required Currency Currency { get; set; }

    /// <summary>The balance from which it begins.</summary>
    public required Money FromAmount
    {
        get => Money.Of(_fromAmount, Currency);
        set => _fromAmount = Columns.AmountOf(value, Currency);
    }

    /// <summary>The annual rate, as a percentage.</summary>
    public required decimal AnnualRate { get; set; }
}
