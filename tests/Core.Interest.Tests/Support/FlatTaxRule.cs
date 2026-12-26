using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>
/// A second tax rule, of the tests' own (PE4 R28): another form of a tax number, no choice of a rate, and rates that go by neither the customer kind nor the
/// form of New Zealand. It shows that nothing but the rule knows a tax.
/// </summary>
public sealed class FlatTaxRule : ITaxRule
{
    private static readonly BusinessDate SecondTable = BusinessDate.Of(2027, 1, 1);

    public string Word => "flat";

    public TaxNumber? Read(string? text) => text is ['T', .. { Length: 4 } digits] && digits.All(char.IsAsciiDigit) ? TaxNumber.Of(text) : null;

    public string? ReasonToRefuse(CustomerKind kind, TaxData taxData, BusinessDate from) => taxData.ChosenRate is null ? null : "noChoice";

    public TaxTreatment Treat(CustomerKind kind, TaxData? taxData, BusinessDate date) => taxData switch
    {
        { Exempt: true } => TaxTreatment.Exempt,
        { TaxNumber: not null } => TaxTreatment.At(Treatment.DefaultRate, TaxRate.Of(date < SecondTable ? 10m : 15m)),
        _ => TaxTreatment.At(Treatment.NoTaxNumber, TaxRate.Of(date < SecondTable ? 20m : 25m)),
    };

    public Money TaxOf(Money interest, TaxRate rate) =>
        UnroundedAmount.FromCalculation(interest.Amount * rate.Value / 100m, interest.Currency).Round(RoundingMode.HalfAwayFromZero);
}
