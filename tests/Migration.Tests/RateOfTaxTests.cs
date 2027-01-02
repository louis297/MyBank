using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Migration.Domain;

namespace MyBank.Migration.Tests;

/// <summary>MG8 R26: the rate at which the new core has to withhold from a customer, as the package gives the customer.</summary>
public sealed class RateOfTaxTests
{
    private static readonly TaxNumber Number = new NewZealandTaxRule().Read("49091850")!;

    private static IEnumerable<TestCaseData> Customers()
    {
        static TestCaseData Of(string name, decimal rate, CustomerKind kind, TaxData? taxData) => new TestCaseData(kind, taxData, rate).SetName($"The_rate_of_{name}");
        foreach (var kind in Enum.GetValues<CustomerKind>())
        {
            yield return Of($"a_{kind}_with_no_tax_data", 45m, kind, null);
            yield return Of($"a_{kind}_with_no_tax_number", 45m, kind, TaxData.Nothing);
            yield return Of($"a_{kind}_who_is_exempt", 0m, kind, new TaxData(Number, null, Exempt: true));
            yield return Of($"a_{kind}_who_is_exempt_and_chose_a_rate", 0m, kind, new TaxData(Number, TaxRate.Of(33m), Exempt: true));
            yield return Of($"a_{kind}_who_chose_one", 39m, kind, new TaxData(Number, TaxRate.Of(39m), Exempt: false));
        }

        yield return Of("a_person_who_chose_none", 33m, CustomerKind.Person, new TaxData(Number, null, Exempt: false));
        yield return Of("an_organisation_that_chose_none", 28m, CustomerKind.Organisation, new TaxData(Number, null, Exempt: false));
    }

    [TestCaseSource(nameof(Customers))]
    public void A_customer_has_the_rate_of_the_table(CustomerKind kind, object? taxData, decimal rate) => Assert.That(RateOfTax.Of(kind, (TaxData?)taxData), Is.EqualTo(rate));
}
