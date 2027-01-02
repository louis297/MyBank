using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R7 and R17 to R23: each canned response of a real Fineract is read into the records that its file holds.</summary>
public sealed class CannedRecordTests
{
    [Test]
    public void An_entity_and_a_person_of_the_list_of_customers() =>
        Assert.That(Page(Canned.Customers, "pageItems").Select(Records.Customer).Select(Text), Is.EqualTo(new[]
        {
            """{"externalId":"C000003","status":"clientStatusType.active","legalForm":"legalFormType.entity","firstname":null,"lastname":null,"fullname":"Demo Corporate 3 Limited","displayName":"Demo Corporate 3 Limited","activationDate":"2026-11-01","submittedOnDate":"2026-11-01","activatedOnDate":"2026-11-01","closedOnDate":null}""",
            """{"externalId":"C000004","status":"clientStatusType.active","legalForm":"legalFormType.person","firstname":"Peter","lastname":"Scott","fullname":null,"displayName":"Peter Scott","activationDate":"2026-11-01","submittedOnDate":"2026-11-01","activatedOnDate":"2026-11-01","closedOnDate":null}""",
        }));

    [Test]
    public void A_closed_customer_has_the_day_on_which_it_was_closed() =>
        Assert.That(Page(Canned.ClosedCustomer, "pageItems").Select(Records.Customer).Select(Text), Is.EqualTo(new[]
        {
            """{"externalId":"C090001","status":"clientStatusType.closed","legalForm":"legalFormType.person","firstname":"Peter","lastname":"Marsh","fullname":null,"displayName":"Peter Marsh","activationDate":"2026-12-06","submittedOnDate":"2026-12-06","activatedOnDate":"2026-12-06","closedOnDate":"2026-12-06"}""",
        }));

    [Test]
    public void The_identifiers_of_a_customer() =>
        Assert.That(Whole(Canned.Identifiers).Entries().Select(identifier => Records.Identifier("C000006", identifier)).Select(Text), Is.EqualTo(new[]
        {
            """{"client":"C000006","documentType":"IRD number","documentKey":"81492026","status":"clientIdentifierStatusType.active"}""",
        }));

    [Test]
    public void A_closed_account_that_never_held_money_and_an_active_one_with_a_hold() =>
        Assert.That(
            Page(Canned.Accounts, "pageItems").Select(account => Records.Account(account, account["clientId"].Whole() == 12 ? "C000012" : "C000013", "SNZD")).Select(Text), Is.EqualTo(new[]
        {
            """{"externalId":"99-0001-0000125-000","client":"C000012","product":"SNZD","currency":"NZD","status":"savingsAccountStatusType.closed","subStatus":"SavingsAccountSubStatusEnum.none","submittedOnDate":"2026-11-01","approvedOnDate":"2026-11-01","activatedOnDate":"2026-11-01","closedOnDate":"2026-11-15","nominalAnnualInterestRate":"3.650000","withHoldTax":true,"allowOverdraft":false,"taxGroup":"Withholding tax (NZD)","lastActiveTransactionDate":"2026-11-01","savingsAmountOnHold":null,"accountBalance":"0.000000","availableBalance":"0.000000","totalDeposits":null,"totalWithdrawals":null,"totalInterestEarned":null,"totalInterestPosted":"0","totalWithholdTax":null,"interestNotPosted":"0","lastInterestCalculationDate":null,"interestPostedTillDate":null}""",
            """{"externalId":"99-0001-0000133-000","client":"C000013","product":"SNZD","currency":"NZD","status":"savingsAccountStatusType.active","subStatus":"SavingsAccountSubStatusEnum.none","submittedOnDate":"2026-11-01","approvedOnDate":"2026-11-01","activatedOnDate":"2026-11-01","closedOnDate":null,"nominalAnnualInterestRate":"3.650000","withHoldTax":true,"allowOverdraft":false,"taxGroup":"Withholding tax (NZD)","lastActiveTransactionDate":"2026-11-30","savingsAmountOnHold":"330.850000","accountBalance":"5170.420000","availableBalance":"4839.570000","totalDeposits":"6266.510000","totalWithdrawals":"1102.480000","totalInterestEarned":"10.340000","totalInterestPosted":"7.750000","totalWithholdTax":"1.360000","interestNotPosted":"2.590000","lastInterestCalculationDate":"2026-12-05","interestPostedTillDate":"2026-12-01"}""",
        }));

    [Test]
    public void A_hold_that_was_released_its_release_a_hold_in_place_and_the_interest_with_its_tax()
    {
        var records = Page(Canned.Holds, "content").Select(transaction => Records.Transaction("99-0001-0000133-000", transaction)).Select(Text).ToList();

        Assert.That(records, Has.Count.EqualTo(11));
        Assert.That(new[] { records[2], records[4], records[8], records[9], records[10] }, Is.EqualTo(new[]
        {
            """{"account":"99-0001-0000133-000","date":"2026-11-15","submittedOnDate":"2026-11-15","transactionType":"savingsAccountTransactionType.onHold","entryType":"DEBIT","amount":"427.080000","runningBalance":"121.670000","reversed":false,"externalId":"GEN-20261115-00020","released":true}""",
            """{"account":"99-0001-0000133-000","date":"2026-11-18","submittedOnDate":"2026-11-18","transactionType":"savingsAccountTransactionType.release","entryType":"CREDIT","amount":"427.080000","runningBalance":"1158.460000","reversed":false,"externalId":"GEN-20261118-00012","released":null}""",
            """{"account":"99-0001-0000133-000","date":"2026-12-01","submittedOnDate":"2026-12-01","transactionType":"savingsAccountTransactionType.onHold","entryType":"DEBIT","amount":"330.850000","runningBalance":"4833.180000","reversed":false,"externalId":"GEN-20261201-00018","released":false}""",
            """{"account":"99-0001-0000133-000","date":"2026-12-01","submittedOnDate":"2026-12-01","transactionType":"savingsAccountTransactionType.withholdTax","entryType":"DEBIT","amount":"1.360000","runningBalance":"4839.570000","reversed":false,"externalId":null,"released":null}""",
            """{"account":"99-0001-0000133-000","date":"2026-12-01","submittedOnDate":"2026-12-01","transactionType":"savingsAccountTransactionType.interestPosting","entryType":"CREDIT","amount":"7.750000","runningBalance":"4840.930000","reversed":false,"externalId":null,"released":null}""",
        }));
        Assert.That(Page(Canned.Transactions, "content").Select(transaction => Records.Transaction("99-0001-0000045-000", transaction)).ToList(), Has.Count.EqualTo(5));
    }

    [Test]
    public void A_GL_account_with_its_latest_entry_and_one_with_none()
    {
        var accounts = Whole(Canned.GlAccounts).Entries().ToDictionary(account => account["id"].Whole());

        Assert.That(Page(Canned.NoLatest, "pageItems"), Is.Empty);
        Assert.That(Page(Canned.LatestByDate, "pageItems").Single()["transactionDate"].Day(), Is.EqualTo(new DateOnly(2026, 12, 5)));
        Assert.That(new[] { Records.GlAccount(accounts[3], Page(Canned.LatestById, "pageItems").Single()), Records.GlAccount(accounts[2], Member.Nothing) }.Select(Text), Is.EqualTo(new[]
        {
            """{"glCode":"2010-NZD","name":"Customer deposits (NZD)","type":"accountType.liability","usage":"accountUsage.detail","disabled":false,"manualEntriesAllowed":false,"runningBalance":"2421927.740000","runningBalanceDate":"2026-12-05"}""",
            """{"glCode":"1900-NZD","name":"Not used, asset (NZD)","type":"accountType.asset","usage":"accountUsage.detail","disabled":false,"manualEntriesAllowed":false,"runningBalance":null,"runningBalanceDate":null}""",
        }));
    }

    [Test]
    public void A_product_with_the_accounting_of_the_read_of_the_one() =>
        Assert.That(Whole(Canned.Products).Entries().Where(product => product["id"].Whole() == 1).Select(product => Records.Product(product, Whole(Canned.Product))).Select(Text), Is.EqualTo(new[]
        {
            """{"shortName":"SNZD","name":"Savings account (NZD)","currency":"NZD","decimalPlaces":2,"nominalAnnualInterestRate":"3.650000","interestCompoundingPeriodType":"savings.interest.period.savingsCompoundingInterestPeriodType.monthly","interestPostingPeriodType":"savings.interest.posting.period.savingsPostingInterestPeriodType.monthly","interestCalculationType":"savingsInterestCalculationType.dailybalance","interestCalculationDaysInYearType":"savingsInterestCalculationDaysInYearType.days365","withHoldTax":true,"allowOverdraft":false,"isDormancyTrackingActive":false,"taxGroup":"Withholding tax (NZD)","accountingRule":"accountingRuleType.cash","accountingMappings":{"incomeFromFeeAccount":"4900-NZD","incomeFromInterest":"4900-NZD","incomeFromPenaltyAccount":"4900-NZD","interestOnSavingsAccount":"5010-NZD","overdraftPortfolioControl":"1900-NZD","savingsControlAccount":"2010-NZD","savingsReferenceAccount":"1010-NZD","transfersInSuspenseAccount":"2900-NZD","writeOffAccount":"5900-NZD"}}""",
        }));

    [Test]
    public void The_tax_of_each_currency() =>
        Assert.That(
            Whole(Canned.TaxGroups).Entries().SelectMany(group => group["taxAssociations"].Entries().Select(association => Records.Tax(group, association))).Select(Text), Is.EqualTo(new[]
        {
            """{"group":"Withholding tax (NZD)","component":"Withholding tax 17.5% (NZD)","percentage":"17.500000","creditAccount":"2030-NZD","startDate":"2009-01-01"}""",
            """{"group":"Withholding tax (USD)","component":"Withholding tax 17.5% (USD)","percentage":"17.500000","creditAccount":"2030-USD","startDate":"2009-01-01"}""",
        }));

    private static string Text(JsonLine line) => line.ToString();

    private static Member Whole(string canned) => new(Canned.Request(canned), string.Empty, Canned.Element(canned));

    private static IReadOnlyList<Member> Page(string canned, string entries) => Whole(canned)[entries].Entries();
}
