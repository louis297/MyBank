using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax;

/// <summary>An interest payment that is about to be made to an account whose product names a tax payable.</summary>
/// <param name="Customer">The customer of the account.</param>
/// <param name="Kind">What the customer is.</param>
/// <param name="TaxPayable">The tax payable of the product.</param>
/// <param name="Money">What the account is to be paid.</param>
internal sealed record InterestToTax(CustomerNumber Customer, CustomerKind Kind, GlAccountNumber TaxPayable, Money Money);

/// <summary>What is to be withheld from an interest payment that is about to be made.</summary>
/// <param name="Customer">The customer of the account.</param>
/// <param name="TaxData">The number of the tax data record that holds for the customer, or null when none does.</param>
/// <param name="TaxPayable">The tax payable of the product.</param>
/// <param name="Withheld">The treatment, the rate and the tax.</param>
internal sealed record TaxToWithhold(CustomerNumber Customer, TaxDataNumber? TaxData, GlAccountNumber TaxPayable, Withheld Withheld);

/// <summary>
/// How the interest payments of both kinds learn their tax (PE4 R16, R17): it reads the tax data that holds for the customers on the business date, in the
/// transaction of the caller, and asks the tax rule. It writes nothing.
/// </summary>
public sealed class TaxAssessing(HeldTaxDataReading taxData, ITaxRule rule)
{
    /// <summary>What is to be withheld from each of these, in their order.</summary>
    internal async Task<IReadOnlyList<TaxToWithhold>> Assess(ModuleTransaction transaction, BusinessDate date, IReadOnlyList<InterestToTax> payments, CancellationToken cancellationToken)
    {
        if (payments.Count == 0)
        {
            return [];
        }

        var held = await taxData.Read(transaction, [.. payments.Select(its => its.Customer).Distinct()], date, cancellationToken);
        return [.. payments.Select(its => Assess(its, held.GetValueOrDefault(its.Customer), date))];
    }

    private TaxToWithhold Assess(InterestToTax its, CustomerTaxData? held, BusinessDate date) =>
        new(its.Customer, held?.Number, its.TaxPayable, Withheld.From(its.Money, its.Kind, held?.TaxData, date, rule));
}
