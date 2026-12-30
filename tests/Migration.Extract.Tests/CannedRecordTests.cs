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

    private static string Text(JsonLine line) => line.ToString();

    private static Member Whole(string canned) => new(Canned.Request(canned), string.Empty, Canned.Element(canned));

    private static IReadOnlyList<Member> Page(string canned, string entries) => Whole(canned)[entries].Entries();
}
