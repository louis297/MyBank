using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;

namespace MyBank.Migration.Domain;

/// <summary>
/// MG8 R26: the rate at which the new core has to withhold from a customer, in percent. It is worked out from the package by a table of this tool's own, and the tax
/// rule that the core is composed with is not asked: a figure that the legacy bank does not give is held by a second path.
/// </summary>
internal static class RateOfTax
{
    private const decimal WithNoTaxNumber = 45;
    private const decimal OfAPerson = 33;
    private const decimal OfAnOrganisation = 28;

    /// <summary>The rate of a customer of a kind, with the tax data that the package gives, or null when it gives none.</summary>
    public static decimal Of(CustomerKind kind, TaxData? taxData) => taxData switch
    {
        { Exempt: true } => 0,
        null or { TaxNumber: null } => WithNoTaxNumber,
        { ChosenRate: { } chosen } => chosen.Value,
        _ => kind == CustomerKind.Person ? OfAPerson : OfAnOrganisation,
    };
}
