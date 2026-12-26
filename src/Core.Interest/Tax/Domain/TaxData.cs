namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>What the bank holds of a customer for the tax rule (PE4 R12): the content of a tax data record, and what a request to set tax data asks for.</summary>
/// <param name="TaxNumber">The tax number that the customer gave, or null.</param>
/// <param name="ChosenRate">The rate that the customer chose, or null.</param>
/// <param name="Exempt">Whether the customer is said to be exempt.</param>
public sealed record TaxData(TaxNumber? TaxNumber, TaxRate? ChosenRate, bool Exempt)
{
    /// <summary>That of a customer who has given the bank nothing.</summary>
    public static TaxData Nothing { get; } = new(null, null, Exempt: false);
}
