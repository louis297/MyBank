namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R17 to R23: the records of an extract, one method for each kind. Each gives one line: every member of the kind's
/// table in the spec, in the order of the table, in Fineract's words and with no id of Fineract's.
/// </summary>
internal static class Records
{
    /// <summary>Fineract's code of a hold (R19).</summary>
    private const string Hold = "savingsAccountTransactionType.onHold";

    public static JsonLine Customer(Member customer)
    {
        var timeline = customer["timeline"];
        return new JsonLine()
            .Text("externalId", customer["externalId"].TextOrNull())
            .Text("status", customer["status"]["code"].Text())
            .Text("legalForm", customer["legalForm"]["code"].TextOrNull())
            .Text("firstname", customer["firstname"].TextOrNull())
            .Text("lastname", customer["lastname"].TextOrNull())
            .Text("fullname", customer["fullname"].TextOrNull())
            .Text("displayName", customer["displayName"].TextOrNull())
            .Text("activationDate", customer["activationDate"].DateOrNull())
            .Text("submittedOnDate", timeline["submittedOnDate"].DateOrNull())
            .Text("activatedOnDate", timeline["activatedOnDate"].DateOrNull())
            .Text("closedOnDate", timeline["closedOnDate"].DateOrNull());
    }

    public static JsonLine Identifier(string? customer, Member identifier) => new JsonLine()
        .Text("client", customer)
        .Text("documentType", identifier["documentType"]["name"].Text())
        .Text("documentKey", identifier["documentKey"].Text())
        .Text("status", identifier["status"].Text());

    public static JsonLine Account(Member account, string? customer, string? product)
    {
        var (timeline, summary) = (account["timeline"], account["summary"]);
        return new JsonLine()
            .Text("externalId", account["externalId"].TextOrNull())
            .Text("client", customer)
            .Text("product", product)
            .Text("currency", account["currency"]["code"].Text())
            .Text("status", account["status"]["code"].Text())
            .Text("subStatus", account["subStatus"]["code"].Text())
            .Text("submittedOnDate", timeline["submittedOnDate"].DateOrNull())
            .Text("approvedOnDate", timeline["approvedOnDate"].DateOrNull())
            .Text("activatedOnDate", timeline["activatedOnDate"].DateOrNull())
            .Text("closedOnDate", timeline["closedOnDate"].DateOrNull())
            .Amount("nominalAnnualInterestRate", account["nominalAnnualInterestRate"].Amount())
            .Flag("withHoldTax", account["withHoldTax"].Flag())
            .Flag("allowOverdraft", account["allowOverdraft"].Flag())
            .Text("taxGroup", account["taxGroup"]["name"].TextOrNull())
            .Text("lastActiveTransactionDate", account["lastActiveTransactionDate"].DateOrNull())
            .Amount("savingsAmountOnHold", account["savingsAmountOnHold"].AmountOrNull())
            .Amount("accountBalance", summary["accountBalance"].AmountOrNull())
            .Amount("availableBalance", summary["availableBalance"].AmountOrNull())
            .Amount("totalDeposits", summary["totalDeposits"].AmountOrNull())
            .Amount("totalWithdrawals", summary["totalWithdrawals"].AmountOrNull())
            .Amount("totalInterestEarned", summary["totalInterestEarned"].AmountOrNull())
            .Amount("totalInterestPosted", summary["totalInterestPosted"].AmountOrNull())
            .Amount("totalWithholdTax", summary["totalWithholdTax"].AmountOrNull())
            .Amount("interestNotPosted", summary["interestNotPosted"].AmountOrNull())
            .Text("lastInterestCalculationDate", summary["lastInterestCalculationDate"].DateOrNull())
            .Text("interestPostedTillDate", summary["interestPostedTillDate"].DateOrNull());
    }

    public static JsonLine Transaction(string? account, Member transaction)
    {
        var type = transaction["transactionType"]["code"].Text();
        return new JsonLine()
            .Text("account", account)
            .Text("date", transaction["date"].Date())
            .Text("submittedOnDate", transaction["submittedOnDate"].Date())
            .Text("transactionType", type)
            .Text("entryType", transaction["entryType"].TextOrNull())
            .Amount("amount", transaction["amount"].Amount())
            .Amount("runningBalance", transaction["runningBalance"].AmountOrNull())
            .Flag("reversed", transaction["reversed"].Flag())
            .Text("externalId", transaction["externalId"].TextOrNull())
            .Flag("released", type == Hold ? IsReleased(transaction["releaseTransactionId"]) : null);
    }

    /// <summary>R19: a hold that was released names its release, and one in place names <c>0</c> or nothing.</summary>
    private static bool IsReleased(Member release) => !release.IsNothing && release.Whole() != 0;

    /// <summary><paramref name="latest"/> is the entry of R20, or nothing for a GL account with no entry.</summary>
    public static JsonLine GlAccount(Member account, Member latest) => new JsonLine()
        .Text("glCode", account["glCode"].TextOrNull())
        .Text("name", account["name"].Text())
        .Text("type", account["type"]["code"].Text())
        .Text("usage", account["usage"]["code"].Text())
        .Flag("disabled", account["disabled"].Flag())
        .Flag("manualEntriesAllowed", account["manualEntriesAllowed"].Flag())
        .Amount("runningBalance", latest["organizationRunningBalance"].AmountOrNull())
        .Text("runningBalanceDate", latest["transactionDate"].DateOrNull());

    /// <summary><paramref name="alone"/> is the read of the one product, which alone gives its accounting (R21).</summary>
    public static JsonLine Product(Member product, Member alone)
    {
        var mappings = new JsonLine();
        foreach (var (name, mapping) in alone["accountingMappings"].Members().OrderBy(mapping => mapping.Name, StringComparer.Ordinal))
        {
            mappings.Text(name, mapping["glCode"].Text());
        }

        return new JsonLine()
            .Text("shortName", product["shortName"].TextOrNull())
            .Text("name", product["name"].Text())
            .Text("currency", product["currency"]["code"].Text())
            .Whole("decimalPlaces", product["currency"]["decimalPlaces"].Whole())
            .Amount("nominalAnnualInterestRate", product["nominalAnnualInterestRate"].Amount())
            .Text("interestCompoundingPeriodType", product["interestCompoundingPeriodType"]["code"].Text())
            .Text("interestPostingPeriodType", product["interestPostingPeriodType"]["code"].Text())
            .Text("interestCalculationType", product["interestCalculationType"]["code"].Text())
            .Text("interestCalculationDaysInYearType", product["interestCalculationDaysInYearType"]["code"].Text())
            .Flag("withHoldTax", product["withHoldTax"].Flag())
            .Flag("allowOverdraft", product["allowOverdraft"].Flag())
            .Flag("isDormancyTrackingActive", product["isDormancyTrackingActive"].Flag())
            .Text("taxGroup", product["taxGroup"]["name"].TextOrNull())
            .Text("accountingRule", product["accountingRule"]["code"].Text())
            .Object("accountingMappings", mappings);
    }

    public static JsonLine Tax(Member group, Member association)
    {
        var component = association["taxComponent"];
        return new JsonLine()
            .Text("group", group["name"].Text())
            .Text("component", component["name"].Text())
            .Amount("percentage", component["percentage"].Amount())
            .Text("creditAccount", component["creditAccount"]["glCode"].TextOrNull())
            .Text("startDate", association["startDate"].DateOrNull());
    }
}
