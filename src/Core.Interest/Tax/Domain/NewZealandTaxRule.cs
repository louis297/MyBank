using MyBank.Core.Accounts.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>New Zealand's resident withholding tax, RWT (PE4 R9 to R11).</summary>
public sealed class NewZealandTaxRule : ITaxRule
{
    public string Word => string.Empty;

    public TaxNumber? Read(string? text) => null;

    public string? ReasonToRefuse(CustomerKind kind, TaxData taxData, BusinessDate from) => null;

    public TaxTreatment Treat(CustomerKind kind, TaxData? taxData, BusinessDate date) => TaxTreatment.Exempt;

    public Money TaxOf(Money interest, TaxRate rate) => Money.Zero(interest.Currency);
}
