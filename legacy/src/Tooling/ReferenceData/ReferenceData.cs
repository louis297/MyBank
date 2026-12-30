namespace MyBank.Legacy.Tooling;

/// <summary>The type of a GL account, by Fineract's id for it.</summary>
public enum GlAccountType
{
    Asset = 1,
    Liability = 2,
    Equity = 3,
    Income = 4,
    Expense = 5,
}

/// <summary>
/// LG2 R3: a GL account of the chart, which holds one currency (R4). Its key is its <c>glCode</c>. Each is of
/// usage "detail", takes no manual entry and is not disabled.
/// </summary>
public sealed record GlAccount(string Code, string Name, GlAccountType Type, string Currency);

/// <summary>LG2 R6: a tax component, credited to a GL account of its currency, by <c>glCode</c>. Its key is its name.</summary>
public sealed record TaxComponent(string Name, decimal Percentage, string CreditAccount, string Currency, DateOnly StartDate);

/// <summary>LG2 R6: a tax group, which holds one tax component, by name. Its key is its name.</summary>
public sealed record TaxGroup(string Name, string Component, string Currency, DateOnly StartDate);

/// <summary>
/// One of the nine GL account mappings Fineract asks every product for (LG2 R9): the name of its field in the body
/// that creates a product, and in <c>accountingMappings</c> of the product Fineract gives back.
/// </summary>
public sealed record Mapping(string RequestField, string AnswerField);

/// <summary>A mapping of a product, and the GL account it names, by <c>glCode</c>.</summary>
public sealed record ProductMapping(Mapping Mapping, string GlCode);

/// <summary>
/// LG2 R7 to R9: a deposit product. Its key is its short name. <see cref="TaxGroup"/> is the name of its tax group,
/// or null when it withholds no tax.
/// </summary>
public sealed record Product(
    string ShortName,
    string Name,
    string Currency,
    int DecimalPlaces,
    decimal NominalAnnualInterestRate,
    string? TaxGroup,
    IReadOnlyList<ProductMapping> Mappings);

/// <summary>LG2 R10: a setting of Fineract that the load checks and does not change.</summary>
public sealed record CheckedSetting(string Name, bool Enabled, long? Value);

/// <summary>
/// LG2 R1 to R10: the legacy bank's reference data, written once. Fineract's ids are written nowhere: the tooling
/// finds each piece by its key on every run.
/// </summary>
public static class ReferenceData
{
    /// <summary>R6: the start date of every tax component and tax group, the opening date of Fineract's one office.</summary>
    public static readonly DateOnly TaxStartDate = new(2009, 1, 1);

    /// <summary>R2: the currencies, in the order every table below follows.</summary>
    private static readonly string[] CurrencyCodes = [.. CurrencyTable.All.Select(currency => currency.Code)];

    /// <summary>R3's table: the code, the name and the type of each account, before its currency is added.</summary>
    private static readonly (string Code, string Name, GlAccountType Type)[] Chart =
    [
        (Settlement, "Settlement", GlAccountType.Asset),
        (NotUsedAsset, "Not used, asset", GlAccountType.Asset),
        (CustomerDeposits, "Customer deposits", GlAccountType.Liability),
        (WithholdingTaxPayable, "Withholding tax payable", GlAccountType.Liability),
        (NotUsedLiability, "Not used, liability", GlAccountType.Liability),
        (NotUsedIncome, "Not used, income", GlAccountType.Income),
        (InterestExpense, "Interest expense", GlAccountType.Expense),
        (NotUsedExpense, "Not used, expense", GlAccountType.Expense),
    ];

    private const string Settlement = "1010";
    private const string NotUsedAsset = "1900";
    private const string CustomerDeposits = "2010";
    private const string WithholdingTaxPayable = "2030";
    private const string NotUsedLiability = "2900";
    private const string NotUsedIncome = "4900";
    private const string InterestExpense = "5010";
    private const string NotUsedExpense = "5900";

    /// <summary>R3: the chart of accounts, in the order of R3's table, NZD first.</summary>
    public static IReadOnlyList<GlAccount> GlAccounts { get; } =
    [
        .. from currency in CurrencyCodes
           from row in Chart
           select new GlAccount(Code(row.Code, currency), $"{row.Name} ({currency})", row.Type, currency),
    ];

    /// <summary>R6: one tax component for each currency.</summary>
    public static IReadOnlyList<TaxComponent> TaxComponents { get; } =
    [
        .. CurrencyCodes.Select(currency => new TaxComponent(
            ComponentName(currency), 17.5m, Code(WithholdingTaxPayable, currency), currency, TaxStartDate)),
    ];

    /// <summary>R6: one tax group for each currency.</summary>
    public static IReadOnlyList<TaxGroup> TaxGroups { get; } =
    [
        .. CurrencyCodes.Select(currency => new TaxGroup(GroupName(currency), ComponentName(currency), currency, TaxStartDate)),
    ];

    /// <summary>R9's table: each mapping, and the account of the chart it names, before its currency is added.</summary>
    private static readonly (Mapping Mapping, string Code)[] MappingTable =
    [
        (new("savingsReferenceAccountId", "savingsReferenceAccount"), Settlement),
        (new("savingsControlAccountId", "savingsControlAccount"), CustomerDeposits),
        (new("interestOnSavingsAccountId", "interestOnSavingsAccount"), InterestExpense),
        (new("overdraftPortfolioControlId", "overdraftPortfolioControl"), NotUsedAsset),
        (new("transfersInSuspenseAccountId", "transfersInSuspenseAccount"), NotUsedLiability),
        (new("incomeFromFeeAccountId", "incomeFromFeeAccount"), NotUsedIncome),
        (new("incomeFromPenaltyAccountId", "incomeFromPenaltyAccount"), NotUsedIncome),
        (new("incomeFromInterestId", "incomeFromInterest"), NotUsedIncome),
        (new("writeOffAccountId", "writeOffAccount"), NotUsedExpense),
    ];

    /// <summary>R9: the nine mappings, in the order of R9's table.</summary>
    public static IReadOnlyList<Mapping> Mappings { get; } = [.. MappingTable.Select(row => row.Mapping)];

    /// <summary>R7: the products, in the order of R7's table.</summary>
    public static IReadOnlyList<Product> Products { get; } =
    [
        .. CurrencyCodes.Select(currency => Make("S", "Savings account", currency, currency == "NZD" ? 3.65m : 1.825m, GroupName(currency))),
        .. CurrencyCodes.Select(currency => Make("C", "Corporate account", currency, 0m, null)),
    ];

    /// <summary>R10: the one setting the load switches on.</summary>
    public static IReadOnlyList<string> SettingsSwitchedOn { get; } = ["enable-business-date"];

    /// <summary>R10: the settings the load checks and does not change, as the image brings them.</summary>
    public static IReadOnlyList<CheckedSetting> CheckedSettings { get; } =
    [
        new("maker-checker", false, null),
        new("rounding-mode", true, 6),
        new("savings-interest-posting-current-period-end", false, null),
        new("allow-backdated-transaction-before-interest-posting", true, null),
        new("enable-auto-generated-external-id", false, null),
    ];

    /// <summary>MG6 R6: Fineract's code whose values are the types of a client identifier.</summary>
    public const string IdentifierCode = "Customer Identifier";

    /// <summary>MG6 R6: the type under which Fineract holds a customer's tax number, a code value that the load adds.</summary>
    public const string TaxNumberType = "IRD number";

    /// <summary>MG6 R6: the place of the type in Fineract's list, after the four of the image.</summary>
    public const int TaxNumberTypePosition = 5;

    /// <summary>MG6 R6: the path of the code; its values are below it.</summary>
    public const string IdentifierCodePath = "/codes/name/Customer%20Identifier";

    /// <summary>R10: every day of the week is a working day.</summary>
    public const string WorkingDays = "FREQ=WEEKLY;INTERVAL=1;BYDAY=MO,TU,WE,TH,FR,SA,SU";

    /// <summary>R10: Fineract's one office.</summary>
    public const long OfficeId = 1;

    /// <summary>R10: the opening date of the office.</summary>
    public static readonly DateOnly OfficeOpeningDate = new(2009, 1, 1);

    /// <summary>R8 and R9: what every product has, as Fineract's ids.</summary>
    public static class ProductTerms
    {
        /// <summary>Compounded monthly.</summary>
        public const int InterestCompoundingPeriodType = 4;

        /// <summary>Posted monthly.</summary>
        public const int InterestPostingPeriodType = 4;

        /// <summary>Worked out on the daily balance.</summary>
        public const int InterestCalculationType = 1;

        /// <summary>365 days in a year.</summary>
        public const int InterestCalculationDaysInYearType = 365;

        /// <summary>Cash based.</summary>
        public const int AccountingRule = 2;
    }

    private static string Code(string code, string currency) => $"{code}-{currency}";

    private static string ComponentName(string currency) => $"Withholding tax 17.5% ({currency})";

    private static string GroupName(string currency) => $"Withholding tax ({currency})";

    private static Product Make(string prefix, string name, string currency, decimal rate, string? taxGroup) => new(
        prefix + currency,
        $"{name} ({currency})",
        currency,
        CurrencyTable.Find(currency)!.DecimalPlaces,
        rate,
        taxGroup,
        [.. MappingTable.Select(row => new ProductMapping(row.Mapping, Code(row.Code, currency)))]);
}
