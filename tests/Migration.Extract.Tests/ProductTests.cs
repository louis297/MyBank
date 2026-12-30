using MyBank.FineractStandIn;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R21: the products with their accounting, and the tax.</summary>
public sealed class ProductTests : ExtractFixture
{
    [Test]
    public async Task A_product_has_its_nine_mappings_by_glCode_in_the_order_of_their_names()
    {
        Fill();

        await IsMade();

        const string Terms = "\"interestCompoundingPeriodType\":\"savings.interest.period.savingsCompoundingInterestPeriodType.monthly\",\"interestPostingPeriodType\":\"savings.interest.posting.period.savingsPostingInterestPeriodType.monthly\",\"interestCalculationType\":\"savingsInterestCalculationType.dailybalance\",\"interestCalculationDaysInYearType\":\"savingsInterestCalculationDaysInYearType.days365\"";
        Assert.That(Lines("products.jsonl"), Is.EqualTo(new[]
        {
            $$$"""{"shortName":"SNZD","name":"Savings account (NZD)","currency":"NZD","decimalPlaces":2,"nominalAnnualInterestRate":"3.650000",{{{Terms}}},"withHoldTax":true,"allowOverdraft":false,"isDormancyTrackingActive":false,"taxGroup":"Withholding tax (NZD)","accountingRule":"accountingRuleType.cash","accountingMappings":{{{Mappings("NZD")}}}}""",
            $$$"""{"shortName":"SUSD","name":"Savings account (USD)","currency":"USD","decimalPlaces":2,"nominalAnnualInterestRate":"1.825000",{{{Terms}}},"withHoldTax":false,"allowOverdraft":false,"isDormancyTrackingActive":false,"taxGroup":null,"accountingRule":"accountingRuleType.cash","accountingMappings":{{{Mappings("USD")}}}}""",
        }));
    }

    [Test]
    public async Task A_tax_group_with_two_components_has_two_records()
    {
        Fill();
        var (_, payable) = Bank.AddChart("AUD");
        Bank.AddTaxGroup(
            "Two taxes",
            new StandInTaxComponent("Second", 5m, payable, new DateOnly(2020, 4, 1)),
            new StandInTaxComponent("First", 12.5m, payable, new DateOnly(2009, 1, 1)));

        await IsMade();

        Assert.That(Lines("taxes.jsonl"), Is.EqualTo(new[]
        {
            """{"group":"Two taxes","component":"First","percentage":"12.500000","creditAccount":"2030-AUD","startDate":"2009-01-01"}""",
            """{"group":"Two taxes","component":"Second","percentage":"5.000000","creditAccount":"2030-AUD","startDate":"2020-04-01"}""",
            """{"group":"Withholding tax (NZD)","component":"Withholding tax 17.5% (NZD)","percentage":"17.500000","creditAccount":"2030-NZD","startDate":"2009-01-01"}""",
        }));
    }

    [Test]
    public async Task Two_products_with_one_short_name_refuse_the_extract()
    {
        Fill();
        Bank.AddProduct("SNZD", "Another", "NZD", 1m, Bank.AddChart("AUD").Accounting, id: 71);

        await IsRefused("products with the one shortName SNZD, by Fineract's id: 1, 71");
    }

    private static string Mappings(string currency) =>
        "{" + string.Join(',', new[]
        {
            ("incomeFromFeeAccount", 4900), ("incomeFromInterest", 4900), ("incomeFromPenaltyAccount", 4900), ("interestOnSavingsAccount", 5010),
            ("overdraftPortfolioControl", 1900), ("savingsControlAccount", 2010), ("savingsReferenceAccount", 1010), ("transfersInSuspenseAccount", 2900), ("writeOffAccount", 5900),
        }.Select(mapping => $"\"{mapping.Item1}\":\"{mapping.Item2}-{currency}\"")) + "}";
}
