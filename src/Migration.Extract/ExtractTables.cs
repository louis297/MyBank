namespace MyBank.Migration.Extract;

/// <summary>The form of a member of a record, as the tables of the MG4 spec give it.</summary>
internal enum MemberForm
{
    Text,
    Date,
    Amount,
    Flag,
    Whole,

    /// <summary>An object of texts: the accounting mappings of a product.</summary>
    Pairs,
}

/// <summary>One member of a record: its name, its form, and whether it may be <c>null</c>.</summary>
internal sealed record MemberOf(string Name, MemberForm Form, bool MayBeNull);

/// <summary>MG4 R24: the table of each data file, its members in their order. This is the one place that a reader takes them from.</summary>
internal static class ExtractTables
{
    /// <summary>Fineract's code of a hold: the one type of transaction whose <c>released</c> is not <c>null</c> (MG4 R19).</summary>
    public const string Hold = "savingsAccountTransactionType.onHold";

    private static readonly Dictionary<string, IReadOnlyList<MemberOf>> Tables = new()
    {
        [DataFile.Accounts] =
        [
            Text("externalId"), Text("client"), Text("product"), Text("currency"), Text("status"), Text("subStatus"),
            DateOrNull("submittedOnDate"), DateOrNull("approvedOnDate"), DateOrNull("activatedOnDate"), DateOrNull("closedOnDate"),
            Amount("nominalAnnualInterestRate"), Flag("withHoldTax"), Flag("allowOverdraft"), TextOrNull("taxGroup"), DateOrNull("lastActiveTransactionDate"),
            AmountOrNull("savingsAmountOnHold"), AmountOrNull("accountBalance"), AmountOrNull("availableBalance"), AmountOrNull("totalDeposits"),
            AmountOrNull("totalWithdrawals"), AmountOrNull("totalInterestEarned"), AmountOrNull("totalInterestPosted"), AmountOrNull("totalWithholdTax"),
            AmountOrNull("interestNotPosted"), DateOrNull("lastInterestCalculationDate"), DateOrNull("interestPostedTillDate"),
        ],
        [DataFile.Customers] =
        [
            Text("externalId"), Text("status"), TextOrNull("legalForm"), TextOrNull("firstname"), TextOrNull("lastname"), TextOrNull("fullname"), TextOrNull("displayName"),
            DateOrNull("activationDate"), DateOrNull("submittedOnDate"), DateOrNull("activatedOnDate"), DateOrNull("closedOnDate"),
        ],
        [DataFile.GlAccounts] =
        [
            Text("glCode"), Text("name"), Text("type"), Text("usage"), Flag("disabled"), Flag("manualEntriesAllowed"), AmountOrNull("runningBalance"),
            DateOrNull("runningBalanceDate"),
        ],
        [DataFile.Identifiers] = [Text("client"), Text("documentType"), Text("documentKey"), Text("status")],
        [DataFile.Products] =
        [
            Text("shortName"), Text("name"), Text("currency"), Whole("decimalPlaces"), Amount("nominalAnnualInterestRate"), Text("interestCompoundingPeriodType"),
            Text("interestPostingPeriodType"), Text("interestCalculationType"), Text("interestCalculationDaysInYearType"), Flag("withHoldTax"), Flag("allowOverdraft"),
            Flag("isDormancyTrackingActive"), TextOrNull("taxGroup"), Text("accountingRule"), new("accountingMappings", MemberForm.Pairs, false),
        ],
        [DataFile.Taxes] = [Text("group"), Text("component"), Amount("percentage"), TextOrNull("creditAccount"), DateOrNull("startDate")],
        [DataFile.Transactions] =
        [
            Text("account"), Date("date"), Date("submittedOnDate"), Text("transactionType"), TextOrNull("entryType"), Amount("amount"), AmountOrNull("runningBalance"),
            Flag("reversed"), TextOrNull("externalId"), new("released", MemberForm.Flag, true),
        ],
    };

    /// <summary>The members of a record of a data file, in the order of its table.</summary>
    public static IReadOnlyList<MemberOf> Of(string file) => Tables[file];

    private static MemberOf Text(string name) => new(name, MemberForm.Text, false);

    private static MemberOf TextOrNull(string name) => new(name, MemberForm.Text, true);

    private static MemberOf Date(string name) => new(name, MemberForm.Date, false);

    private static MemberOf DateOrNull(string name) => new(name, MemberForm.Date, true);

    private static MemberOf Amount(string name) => new(name, MemberForm.Amount, false);

    private static MemberOf AmountOrNull(string name) => new(name, MemberForm.Amount, true);

    private static MemberOf Flag(string name) => new(name, MemberForm.Flag, false);

    private static MemberOf Whole(string name) => new(name, MemberForm.Whole, false);
}
