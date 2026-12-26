namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>A treatment and its rate, as the tax rule gives them (PE4 R8). One that is exempt has no rate, and every other has one.</summary>
public sealed record TaxTreatment
{
    private TaxTreatment(Treatment treatment, TaxRate? rate) => (Treatment, Rate) = (treatment, rate);

    /// <summary>That of a customer from whom nothing is withheld.</summary>
    public static TaxTreatment Exempt { get; } = new(Treatment.Exempt, rate: null);

    public Treatment Treatment { get; }

    /// <summary>The rate, or null when the customer is exempt.</summary>
    public TaxRate? Rate { get; }

    /// <summary>A treatment by which tax is withheld at a rate. Throws for the one that has none.</summary>
    public static TaxTreatment At(Treatment treatment, TaxRate rate)
    {
        ArgumentNullException.ThrowIfNull(rate);
        return treatment == Treatment.Exempt ? throw new ArgumentException("What is exempt has no rate.", nameof(treatment)) : new TaxTreatment(treatment, rate);
    }
}
