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

/// <summary>
/// MG2 R6: what a data profile says of a member. The kind is fixed here, member by member, and is never guessed from the values.
/// </summary>
internal enum MemberKind
{
    /// <summary>What names a record: a profile gives the lowest and the highest.</summary>
    Key,

    /// <summary>One of a few values: a profile gives each.</summary>
    Code,

    Date,

    Amount,

    /// <summary>A free text, such as a name or a tax number: a profile gives its lengths and its shapes, and never a value (R8).</summary>
    Text,
}

/// <summary>One member of a record: its name, its form, whether it may be <c>null</c>, and its kind.</summary>
internal sealed record MemberOf(string Name, MemberForm Form, bool MayBeNull, MemberKind Kind);

/// <summary>MG4 R24: the table of each data file, its members in their order. This is the one place that a reader takes them from.</summary>
internal static class ExtractTables
{
    /// <summary>Fineract's code of a hold: the one type of transaction whose <c>released</c> is not <c>null</c> (MG4 R19).</summary>
    public const string Hold = "savingsAccountTransactionType.onHold";

    private static readonly Dictionary<string, IReadOnlyList<MemberOf>> Tables = new()
    {
        [DataFile.Accounts] =
        [
            Key("externalId"), Key("client"), Code("product"), Code("currency"), Code("status"), Code("subStatus"),
            DateOrNull("submittedOnDate"), DateOrNull("approvedOnDate"), DateOrNull("activatedOnDate"), DateOrNull("closedOnDate"),
            Rate("nominalAnnualInterestRate"), Flag("withHoldTax"), Flag("allowOverdraft"), CodeOrNull("taxGroup"), DateOrNull("lastActiveTransactionDate"),
            AmountOrNull("savingsAmountOnHold"), AmountOrNull("accountBalance"), AmountOrNull("availableBalance"), AmountOrNull("totalDeposits"),
            AmountOrNull("totalWithdrawals"), AmountOrNull("totalInterestEarned"), AmountOrNull("totalInterestPosted"), AmountOrNull("totalWithholdTax"),
            AmountOrNull("interestNotPosted"), DateOrNull("lastInterestCalculationDate"), DateOrNull("interestPostedTillDate"),
        ],
        [DataFile.Customers] =
        [
            Key("externalId"), Code("status"), CodeOrNull("legalForm"), TextOrNull("firstname"), TextOrNull("lastname"), TextOrNull("fullname"), TextOrNull("displayName"),
            DateOrNull("activationDate"), DateOrNull("submittedOnDate"), DateOrNull("activatedOnDate"), DateOrNull("closedOnDate"),
        ],
        [DataFile.GlAccounts] =
        [
            Key("glCode"), Text("name"), Code("type"), Code("usage"), Flag("disabled"), Flag("manualEntriesAllowed"), AmountOrNull("runningBalance"),
            DateOrNull("runningBalanceDate"),
        ],
        [DataFile.Identifiers] = [Key("client"), Code("documentType"), Text("documentKey"), Code("status")],
        [DataFile.Products] =
        [
            Key("shortName"), Text("name"), Code("currency"), Whole("decimalPlaces"), Rate("nominalAnnualInterestRate"), Code("interestCompoundingPeriodType"),
            Code("interestPostingPeriodType"), Code("interestCalculationType"), Code("interestCalculationDaysInYearType"), Flag("withHoldTax"), Flag("allowOverdraft"),
            Flag("isDormancyTrackingActive"), CodeOrNull("taxGroup"), Code("accountingRule"), new("accountingMappings", MemberForm.Pairs, false, MemberKind.Code),
        ],
        [DataFile.Taxes] = [Code("group"), Code("component"), Rate("percentage"), CodeOrNull("creditAccount"), DateOrNull("startDate")],
        [DataFile.Transactions] =
        [
            Key("account"), Date("date"), Date("submittedOnDate"), Code("transactionType"), CodeOrNull("entryType"), Amount("amount"), AmountOrNull("runningBalance"),
            Flag("reversed"), KeyOrNull("externalId"), new("released", MemberForm.Flag, true, MemberKind.Code),
        ],
    };

    /// <summary>The members of a record of a data file, in the order of its table.</summary>
    public static IReadOnlyList<MemberOf> Of(string file) => Tables[file];

    private static MemberOf Key(string name) => new(name, MemberForm.Text, false, MemberKind.Key);

    private static MemberOf KeyOrNull(string name) => new(name, MemberForm.Text, true, MemberKind.Key);

    private static MemberOf Code(string name) => new(name, MemberForm.Text, false, MemberKind.Code);

    private static MemberOf CodeOrNull(string name) => new(name, MemberForm.Text, true, MemberKind.Code);

    private static MemberOf Text(string name) => new(name, MemberForm.Text, false, MemberKind.Text);

    private static MemberOf TextOrNull(string name) => new(name, MemberForm.Text, true, MemberKind.Text);

    private static MemberOf Date(string name) => new(name, MemberForm.Date, false, MemberKind.Date);

    private static MemberOf DateOrNull(string name) => new(name, MemberForm.Date, true, MemberKind.Date);

    private static MemberOf Amount(string name) => new(name, MemberForm.Amount, false, MemberKind.Amount);

    private static MemberOf AmountOrNull(string name) => new(name, MemberForm.Amount, true, MemberKind.Amount);

    /// <summary>A rate has the form of an amount, and is a code: there are few of them, and a profile gives each.</summary>
    private static MemberOf Rate(string name) => new(name, MemberForm.Amount, false, MemberKind.Code);

    private static MemberOf Flag(string name) => new(name, MemberForm.Flag, false, MemberKind.Code);

    private static MemberOf Whole(string name) => new(name, MemberForm.Whole, false, MemberKind.Code);
}
