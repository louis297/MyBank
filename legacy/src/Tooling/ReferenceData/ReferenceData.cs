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

    /// <summary>R3: the chart of accounts, in the order of R3's table, NZD first.</summary>
    public static IReadOnlyList<GlAccount> GlAccounts { get; } = [];

    /// <summary>R6: one tax component for each currency.</summary>
    public static IReadOnlyList<TaxComponent> TaxComponents { get; } = [];

    /// <summary>R6: one tax group for each currency.</summary>
    public static IReadOnlyList<TaxGroup> TaxGroups { get; } = [];

    /// <summary>R9: the nine mappings, in the order of R9's table.</summary>
    public static IReadOnlyList<Mapping> Mappings { get; } = [];

    /// <summary>R7: the products, in the order of R7's table.</summary>
    public static IReadOnlyList<Product> Products { get; } = [];

    /// <summary>R10: the one setting the load switches on.</summary>
    public static IReadOnlyList<string> SettingsSwitchedOn { get; } = [];

    /// <summary>R10: the settings the load checks and does not change.</summary>
    public static IReadOnlyList<CheckedSetting> CheckedSettings { get; } = [];

    /// <summary>R10: every day of the week is a working day.</summary>
    public const string WorkingDays = "";

    /// <summary>R10: Fineract's one office.</summary>
    public const long OfficeId = 0;

    /// <summary>R10: the opening date of the office.</summary>
    public static readonly DateOnly OfficeOpeningDate = default;

    /// <summary>R8 and R9: what every product has, as Fineract's ids.</summary>
    public static class ProductTerms
    {
        /// <summary>Compounded monthly.</summary>
        public const int InterestCompoundingPeriodType = 0;

        /// <summary>Posted monthly.</summary>
        public const int InterestPostingPeriodType = 0;

        /// <summary>Worked out on the daily balance.</summary>
        public const int InterestCalculationType = 0;

        /// <summary>365 days in a year.</summary>
        public const int InterestCalculationDaysInYearType = 0;

        /// <summary>Cash based.</summary>
        public const int AccountingRule = 0;
    }
}
