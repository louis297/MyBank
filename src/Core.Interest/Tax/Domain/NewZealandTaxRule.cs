using MyBank.Core.Accounts.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>
/// New Zealand's resident withholding tax, RWT (PE4 R9 to R11). A person is resident in New Zealand, and an organisation is a company that has told the bank
/// that it is one and is no Māori authority. The rates are those of the Income Tax Act 2007, schedule 1, part D, tables 2 and 3.
/// </summary>
public sealed class NewZealandTaxRule : ITaxRule
{
    /// <summary>The rate of whoever gave no IRD number, whatever the kind.</summary>
    private static readonly TaxRate NoNumber = TaxRate.Of(45m);

    /// <summary>The rates of each kind: what it may choose, and what it gets when it chooses none. The table holds for every date.</summary>
    private static readonly Dictionary<CustomerKind, Rates> Table = new()
    {
        [CustomerKind.Person] = new(Offered(10.5m, 17.5m, 30m, 33m, 39m), TaxRate.Of(33m)),
        [CustomerKind.Organisation] = new(Offered(28m, 33m, 39m), TaxRate.Of(28m)),
    };

    public string Word => "nzRwt";

    public TaxNumber? Read(string? text) => IrdNumber.Of(text) is { } digits ? TaxNumber.Of(digits) : null;

    public string? ReasonToRefuse(CustomerKind kind, TaxData taxData, BusinessDate from)
    {
        ArgumentNullException.ThrowIfNull(taxData);
        return taxData switch
        {
            { TaxNumber: null, ChosenRate: not null } => "rateWithoutTaxNumber",
            { TaxNumber: null, Exempt: true } => "exemptWithoutTaxNumber",
            { ChosenRate: { } rate } when !Table[kind].Offered.Contains(rate) => "rateNotOffered",
            _ => null,
        };
    }

    public TaxTreatment Treat(CustomerKind kind, TaxData? taxData, BusinessDate date) => taxData switch
    {
        { Exempt: true } => TaxTreatment.Exempt,
        null or { TaxNumber: null } => TaxTreatment.At(Treatment.NoTaxNumber, NoNumber),
        { ChosenRate: { } rate } => TaxTreatment.At(Treatment.ChosenRate, rate),
        _ => TaxTreatment.At(Treatment.DefaultRate, Table[kind].Default),
    };

    /// <summary>
    /// The money times the rate, divided by one hundred, which is exact: an amount has at most four decimal places and a rate two. Then it is rounded to the
    /// minor unit, half away from zero (R11). No rule of Inland Revenue that was read names a mode.
    /// </summary>
    public Money TaxOf(Money interest, TaxRate rate)
    {
        ArgumentNullException.ThrowIfNull(interest);
        ArgumentNullException.ThrowIfNull(rate);
        return UnroundedAmount.FromCalculation(interest.Amount * rate.Value / 100m, interest.Currency).Round(RoundingMode.HalfAwayFromZero);
    }

    private static HashSet<TaxRate> Offered(params decimal[] rates) => [.. rates.Select(TaxRate.Of)];

    private sealed record Rates(HashSet<TaxRate> Offered, TaxRate Default);
}
