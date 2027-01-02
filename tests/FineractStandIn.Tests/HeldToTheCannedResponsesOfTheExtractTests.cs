namespace MyBank.FineractStandIn.Tests;

/// <summary>
/// MG4 R30, CH9 R34: the same for the canned responses of the extract, and for every member that the extract reads. A
/// member that Fineract leaves out is left out by the stand-in too.
/// </summary>
public sealed partial class HeldToTheCannedResponsesTests
{
    private const string ById = "orderBy=id_sortOrder=ASC";
    private const string OneEntry = "dateFormat=yyyy-MM-dd_locale=en_limit=1";
    private const string Mappings = "accountingMappings.";

    private static readonly DateOnly First = new(2026, 11, 1);
    private static readonly DateOnly LastClosed = new(2026, 12, 5);
    private static readonly DateOnly OpenDate = new(2026, 12, 6);

    private static readonly string[] TransactionMembers =
    [
        "id", "transactionType.code", "entryType", "date", "submittedOnDate", "amount", "runningBalance", "reversed", "externalId", "releaseTransactionId",
    ];

    private static readonly string[] CustomerMembers =
    [
        "totalFilteredRecords", "pageItems[].id", "pageItems[].externalId", "pageItems[].status.code", "pageItems[].legalForm.code", "pageItems[].firstname",
        "pageItems[].lastname", "pageItems[].fullname", "pageItems[].displayName", "pageItems[].activationDate", "pageItems[].timeline.submittedOnDate",
        "pageItems[].timeline.activatedOnDate", "pageItems[].timeline.closedOnDate",
    ];

    [Test]
    public async Task For_an_extract_the_business_date()
    {
        await using var bank = await Empty();
        bank.BusinessDate = OpenDate;

        await AssertSame(bank, "/businessdate", "extract/businessdate", 200, ["[].type", "[].date"]);
    }

    [Test]
    public async Task For_an_extract_the_number_of_journal_entries_and_none_after_the_date()
    {
        await using var bank = await Empty();
        bank.BusinessDate = First;
        var account = bank.AddAccount("99-0001-0000045-000", ReferenceData(bank));
        for (var entries = 0; entries < 3060; entries += 2)
        {
            account.Deposit(1m);
        }

        bank.BusinessDate = new DateOnly(2026, 12, 5);
        account.Withdraw(1m);

        await AssertSame(
            bank, "/journalentries?limit=1&orderBy=id&sortOrder=DESC", "extract/journalentries_limit=1_orderBy=id_sortOrder=DESC", 200,
            ["totalFilteredRecords", "pageItems[].transactionDate", "pageItems[].submittedOnDate"]);
        await AssertSame(
            bank, "/journalentries?fromDate=2026-12-06&dateFormat=yyyy-MM-dd&locale=en&limit=1", "extract/journalentries_fromDate=2026-12-06_" + OneEntry, 200,
            ["totalFilteredRecords", "pageItems"]);
    }

    [Test]
    public async Task For_an_extract_the_reference_data()
    {
        await using var bank = await Empty();
        ReferenceData(bank);

        await AssertSame(
            bank, "/glaccounts", "extract/glaccounts", 200,
            ["[].id", "[].glCode", "[].name", "[].type.code", "[].usage.code", "[].disabled", "[].manualEntriesAllowed"]);
        await AssertSame(
            bank, "/taxes/group", "extract/taxes_group", 200,
            [
                "[].name", "[].taxAssociations[].startDate", "[].taxAssociations[].taxComponent.name", "[].taxAssociations[].taxComponent.percentage",
                "[].taxAssociations[].taxComponent.creditAccount.glCode",
            ]);
        await AssertSame(
            bank, "/savingsproducts", "extract/savingsproducts", 200,
            [
                "[].id", "[].shortName", "[].name", "[].currency.code", "[].currency.decimalPlaces", "[].nominalAnnualInterestRate", "[].interestCompoundingPeriodType.code",
                "[].interestPostingPeriodType.code", "[].interestCalculationType.code", "[].interestCalculationDaysInYearType.code", "[].withHoldTax", "[].allowOverdraft",
                "[].isDormancyTrackingActive", "[].taxGroup.name", "[].accountingRule.code", "[].accountingMappings",
            ]);
        await AssertSame(
            bank, "/savingsproducts/1", "extract/savingsproducts_1", 200,
            [
                Mappings + "savingsReferenceAccount.glCode", Mappings + "overdraftPortfolioControl.glCode", Mappings + "incomeFromFeeAccount.glCode",
                Mappings + "incomeFromPenaltyAccount.glCode", Mappings + "incomeFromInterest.glCode", Mappings + "interestOnSavingsAccount.glCode",
                Mappings + "writeOffAccount.glCode", Mappings + "savingsControlAccount.glCode", Mappings + "transfersInSuspenseAccount.glCode",
            ]);
        await AssertSame(
            bank, "/savingsproducts/99", "extract/savingsproducts_99.404", 404, ["userMessageGlobalisationCode"]);
    }

    [Test]
    public async Task For_an_extract_the_customers_and_the_identifiers_of_one()
    {
        await using var bank = await Empty();
        bank.AddEntity("C000001", "Demo Corporate 1 Limited", First);
        bank.AddEntity("C000002", "Demo Corporate 2 Limited", First);
        bank.AddEntity("C000003", "Demo Corporate 3 Limited", First);
        bank.AddPerson("C000004", "Peter", "Scott", First);
        bank.AddPerson("C000005", "Ana", "Kahu", First);
        bank.NextIdentifierId = 6;
        bank.AddPerson("C000006", "David", "White", First).AddIdentifier("IRD number", "81492026");
        for (var number = 7; number <= 137; number++)
        {
            bank.AddPerson($"C{number:000000}", "Ana", "Kahu", First);
        }

        await AssertSame(bank, "/clients?offset=2&limit=2&orderBy=id&sortOrder=ASC", "extract/clients_offset=2_limit=2_" + ById, 200, CustomerMembers);
        await AssertSame(
            bank, "/clients/6/identifiers", "extract/clients_6_identifiers", 200, ["[].id", "[].documentType.name", "[].documentKey", "[].status"]);
    }

    [Test]
    public async Task For_an_extract_a_customer_who_is_closed()
    {
        await using var bank = await Empty();
        for (var number = 1; number <= 388; number++)
        {
            bank.AddPerson($"C{number:000000}", "Ana", "Kahu", First);
        }

        bank.AddPerson("C090001", "Peter", "Marsh", OpenDate).ClosedOn = OpenDate;

        await AssertSame(bank, "/clients?offset=388&limit=1&orderBy=id&sortOrder=ASC", "extract/clients_offset=388_limit=1_" + ById, 200, CustomerMembers);
    }

    [Test]
    public async Task For_an_extract_two_accounts_of_the_list_and_the_transactions_of_one()
    {
        await using var bank = await Empty();
        var savings = ReferenceData(bank);
        var accounts = new List<StandInAccount>();
        for (var number = 1; number <= 170; number++)
        {
            var name = number switch { 15 => "99-0001-0000125-000", 16 => "99-0001-0000133-000", _ => $"99-0002-{number:0000000}-000" };
            accounts.Add(bank.AddAccount(name, savings).OpenedOn(First));
            accounts[^1].ClientId = number - 3;
        }

        accounts[14].Close(new DateOnly(2026, 11, 15));
        var account = accounts[15];
        Book(bank, First, 32, 61, () => account.Deposit(1051.02m, externalId: "GEN-20261101-00151"));
        Book(bank, new(2026, 11, 12), 442, 801, () => account.Withdraw(502.27m, externalId: "GEN-20261112-00015"));
        Book(bank, new(2026, 11, 15), 559, 1001, () => account.Hold(427.08m, externalId: "GEN-20261115-00020"));
        Book(bank, new(2026, 11, 16), 600, 1001, () => account.Deposit(609.71m, externalId: "GEN-20261116-00016"));
        Book(bank, new(2026, 11, 18), 664, 1101, () => account.Release(559, externalId: "GEN-20261118-00012"));
        Book(bank, new(2026, 11, 18), 665, 1101, () => account.Withdraw(308.77m, externalId: "GEN-20261118-00013"));
        Book(bank, new(2026, 11, 20), 772, 1201, () => account.Deposit(4605.78m, externalId: "GEN-20261120-00014"));
        Book(bank, new(2026, 11, 30), 1191, 2001, () => account.Withdraw(291.44m, externalId: "GEN-20261130-00009"));
        Book(bank, new(2026, 12, 1), 1238, 2101, () => account.Hold(330.85m, externalId: "GEN-20261201-00018"));
        Book(bank, new(2026, 12, 1), 1292, 2201, () => account.WithholdTax(1.36m));
        Book(bank, new(2026, 12, 1), 1293, 2203, () => account.PostInterest(7.75m));
        account.ShowsInterest(2.59m, LastClosed);

        await AssertSame(
            bank, "/savingsaccounts?offset=14&limit=2&orderBy=id&sortOrder=ASC", "extract/savingsaccounts_offset=14_limit=2_" + ById, 200,
            [
                "totalFilteredRecords", "pageItems[].id", "pageItems[].externalId", "pageItems[].clientId", "pageItems[].savingsProductId", "pageItems[].currency.code",
                "pageItems[].status.code", "pageItems[].subStatus.code", "pageItems[].timeline.submittedOnDate", "pageItems[].timeline.approvedOnDate",
                "pageItems[].timeline.activatedOnDate", "pageItems[].timeline.closedOnDate", "pageItems[].nominalAnnualInterestRate", "pageItems[].withHoldTax",
                "pageItems[].allowOverdraft", "pageItems[].taxGroup.name", "pageItems[].lastActiveTransactionDate", "pageItems[].savingsAmountOnHold",
                "pageItems[].summary.accountBalance", "pageItems[].summary.availableBalance", "pageItems[].summary.totalDeposits", "pageItems[].summary.totalWithdrawals",
                "pageItems[].summary.totalInterestEarned", "pageItems[].summary.totalInterestPosted", "pageItems[].summary.totalWithholdTax",
                "pageItems[].summary.interestNotPosted", "pageItems[].summary.lastInterestCalculationDate", "pageItems[].summary.interestPostedTillDate",
            ]);
        await AssertSame(
            bank, "/savingsaccounts/16/transactions/search?offset=0&limit=200&orderBy=id&sortOrder=ASC",
            "extract/savingsaccounts_16_transactions_search_offset=0_limit=200_" + ById, 200, ["total", .. TransactionMembers.Select(member => "content[]." + member)]);
    }

    [Test]
    public async Task For_an_extract_the_transactions_of_an_account_with_no_hold()
    {
        await using var bank = await Empty();
        var account = bank.AddAccount("99-0001-0000045-000", ReferenceData(bank), id: 8);
        Book(bank, First, 25, 47, () => account.Deposit(4731.81m, externalId: "GEN-20261101-00136"));
        Book(bank, new(2026, 11, 9), 335, 601, () => account.Deposit(4272.26m, externalId: "GEN-20261109-00014"));
        Book(bank, new(2026, 11, 24), 938, 1701, () => account.Withdraw(1051.98m, externalId: "GEN-20261124-00017"));
        Book(bank, new(2026, 12, 1), 1278, 2201, () => account.WithholdTax(4.00m));
        Book(bank, new(2026, 12, 1), 1279, 2203, () => account.PostInterest(22.86m));

        await AssertSame(
            bank, "/savingsaccounts/8/transactions/search?offset=0&limit=200&orderBy=id&sortOrder=ASC",
            "extract/savingsaccounts_8_transactions_search_offset=0_limit=200_" + ById, 200, ["total", .. TransactionMembers.Select(member => "content[]." + member)]);
    }

    [Test]
    public async Task For_an_extract_the_latest_journal_entry_of_a_GL_account()
    {
        await using var bank = await Empty();
        var account = bank.AddAccount("99-0001-0000045-000", ReferenceData(bank));
        bank.BusinessDate = LastClosed;
        account.Deposit(2_421_927.74m);
        bank.RunJob();
        bank.BusinessDate = OpenDate;

        await AssertSame(
            bank, "/journalentries?glAccountId=3&toDate=2026-12-05&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=entry_date&sortOrder=DESC",
            "extract/journalentries_glAccountId=3_toDate=2026-12-05_" + OneEntry + "_orderBy=entry_date_sortOrder=DESC", 200, ["pageItems[].transactionDate"]);
        await AssertSame(
            bank, "/journalentries?glAccountId=3&fromDate=2026-12-05&toDate=2026-12-05&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=id&sortOrder=DESC&runningBalance=true",
            "extract/journalentries_glAccountId=3_fromDate=2026-12-05_toDate=2026-12-05_" + OneEntry + "_orderBy=id_sortOrder=DESC_runningBalance=true", 200,
            ["pageItems[].transactionDate", "pageItems[].organizationRunningBalance", "pageItems[].runningBalanceComputed"]);
        await AssertSame(
            bank, "/journalentries?glAccountId=2&toDate=2026-12-05&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=entry_date&sortOrder=DESC",
            "extract/journalentries_glAccountId=2_toDate=2026-12-05_" + OneEntry + "_orderBy=entry_date_sortOrder=DESC", 200, ["totalFilteredRecords", "pageItems"]);
    }

    /// <summary>
    /// The chart, the tax and the products of the legacy bank (LG2 R3 to R8), with the ids that Fineract gave them. Gives back
    /// the product <c>SNZD</c>.
    /// </summary>
    private static long ReferenceData(StandIn bank)
    {
        var (nzd, nzdTax) = bank.AddChart("NZD");
        var (usd, usdTax) = bank.AddChart("USD");
        var from = new DateOnly(2009, 1, 1);
        var tax = bank.AddTaxGroup("Withholding tax (NZD)", new StandInTaxComponent("Withholding tax 17.5% (NZD)", 17.5m, nzdTax, from));
        var taxOnDollars = bank.AddTaxGroup("Withholding tax (USD)", new StandInTaxComponent("Withholding tax 17.5% (USD)", 17.5m, usdTax, from));
        bank.AddProduct("CNZD", "Corporate account (NZD)", "NZD", 0m, nzd, id: 3);
        var savings = bank.AddProduct("SNZD", "Savings account (NZD)", "NZD", 3.65m, nzd, tax, id: 1);
        bank.AddProduct("CUSD", "Corporate account (USD)", "USD", 0m, usd, id: 4);
        bank.AddProduct("SUSD", "Savings account (USD)", "USD", 1.825m, usd, taxOnDollars, id: 2);
        return savings;
    }
}
