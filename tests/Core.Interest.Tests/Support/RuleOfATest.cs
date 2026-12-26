using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>A tax rule that taxes everyone at 10 and gives this tax for any interest, right or wrong (PE4 R8).</summary>
public sealed class RuleOfATest(Money tax) : ITaxRule
{
    public string Word => "ofATest";

    public TaxNumber? Read(string? text) => null;

    public string? ReasonToRefuse(CustomerKind kind, TaxData taxData, BusinessDate from) => null;

    public TaxTreatment Treat(CustomerKind kind, TaxData? taxData, BusinessDate date) => TaxTreatment.At(Treatment.NoTaxNumber, TaxRate.Of(10m));

    public Money TaxOf(Money interest, TaxRate rate) => tax;
}
