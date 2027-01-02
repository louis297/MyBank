using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract;

/// <summary>
/// The tables of the mapping spec (MG2 R20 to R30), as code: one row for each of their rows, and none that they do not have. A
/// value with no row stops whoever asks, and is never guessed. The control totals take their names from the same rows (MG9 R23).
/// </summary>
internal static class Mapping
{
    /// <summary>The most characters of a name (MG2 R22) and of a stated reason (MG2 R27), counted in Unicode as the new core counts them (CL2 R5).</summary>
    public const int LongestText = 140;

    /// <summary>The accounting mapping of a product that names the GL account of its accounts.</summary>
    private const string ControlAccount = "savingsControlAccount";

    private const string Rate = "nominalAnnualInterestRate";

    private const int MostPlacesOfARate = 4;

    private const string Asset = "asset";

    private const string Liability = "liability";

    private const string Expense = "expense";

    private const string Debits = "debits";

    private const string AllActivity = "allActivity";

    /// <summary>MG2 R22: the customer kind of a person, who alone has a chosen rate (MG2 R23).</summary>
    public const string Person = "person";

    /// <summary>MG2 R22: the customer kind of an entity.</summary>
    public const string Organisation = "organisation";

    /// <summary>MG2 R23: the one percentage that the mapping has a row for.</summary>
    public const decimal ChosenRate = 17.5m;

    /// <summary>MG2 R25, the first table: the product of an account whose rate is its product's.</summary>
    private static readonly ProductRow[] Products = [new("SNZD", "SNZD", true), new("SUSD", "SUSD", true), new("CNZD", "CNZD", false), new("CUSD", "CUSD", false)];

    /// <summary>MG2 R25, the second table: the product of an account whose rate is not its product's.</summary>
    private static readonly RateRow[] ProductsOfRates = [new("SNZD", 3.65m, "SNZD-OLD")];

    /// <summary>MG2 R25: what a product that an account is taken on from is, member by member.</summary>
    private static readonly (string Member, object Value)[] ProductIs =
    [
        ("decimalPlaces", (long)MappingCurrency.DecimalPlaces),
        ("interestCompoundingPeriodType", "savings.interest.period.savingsCompoundingInterestPeriodType.monthly"),
        ("interestPostingPeriodType", "savings.interest.posting.period.savingsPostingInterestPeriodType.monthly"),
        ("interestCalculationType", "savingsInterestCalculationType.dailybalance"),
        ("interestCalculationDaysInYearType", "savingsInterestCalculationDaysInYearType.days365"),
        ("allowOverdraft", false),
        ("isDormancyTrackingActive", false),
        ("accountingRule", "accountingRuleType.cash"),
    ];

    /// <summary>MG2 R27: the sub-statuses that block an account. The new core has no freeze that blocks credits alone.</summary>
    private static readonly BlockRow[] Blocks =
    [
        new(LegacyCodes.AccountSubStatusStart + "blockDebit", Debits, new(Debits, "Taken on with a block on debits")),
        new(LegacyCodes.AccountSubStatusStart + "block", AllActivity, new(AllActivity, "Taken on with a block on all activity")),
        new(LegacyCodes.AccountSubStatusStart + "blockCredit", "credits", new(AllActivity, "Taken on with a block on credits, kept as a block on all activity")),
    ];

    /// <summary>MG2 R30: the GL accounts of the legacy bank, in the ordinal order of their codes.</summary>
    public static IReadOnlyList<GlRow> GlAccounts { get; } =
    [
        .. GlOf("1010", GlRow.Debit, Asset),
        .. GlOf("1900", GlRow.Debit, null),
        .. GlOf("2010", GlRow.Credit, Liability, bringsItsBalance: false),
        .. GlOf("2030", GlRow.Credit, Liability),
        .. GlOf("2900", GlRow.Credit, null),
        .. GlOf("4900", GlRow.Credit, null),
        .. GlOf("5010", GlRow.Debit, Expense),
        .. GlOf("5900", GlRow.Debit, null),
    ];

    /// <summary>MG2 R22: the customer kind of a legal form, or null when the mapping has none.</summary>
    public static string? FindCustomerKind(string? legalForm) => legalForm switch
    {
        "legalFormType.person" => Person,
        "legalFormType.entity" => Organisation,
        _ => null,
    };

    public static ProductRow? FindProduct(string shortName) => Array.Find(Products, row => row.ShortName == shortName);

    /// <summary>The product that pays a rate, for an account whose rate is not its product's, or null when the mapping has none.</summary>
    public static RateRow? FindProductOfRate(string shortName, decimal rate) => Array.Find(ProductsOfRates, row => row.ShortName == shortName && row.Rate == rate);

    /// <summary>
    /// The members of a legacy product that are not what the mapping was written for: its currency, its parameters, its rate, and
    /// the GL account that its accounts stand under, by the name that it has among the accounting mappings.
    /// </summary>
    public static IEnumerable<string> WhatDiffers(ReadRecord product)
    {
        var currency = product.Text("currency");
        return
        [
            .. MappingCurrency.Find(currency) is null ? ["currency"] : Array.Empty<string>(),
            .. ProductIs.Where(member => !member.Value.Equals(product[member.Member])).Select(member => member.Member),
            .. HasARateToAsk(product) ? Array.Empty<string>() : [Rate],
            .. product.Pairs("accountingMappings").Contains((ControlAccount, DepositsOf(currency))) ? Array.Empty<string>() : [ControlAccount],
        ];
    }

    /// <summary>Whether a package can name the rate of a product: the new core has rates from 0 to 100, with at most four decimal places (PE1 R9). Of a corporate one it names none.</summary>
    private static bool HasARateToAsk(ReadRecord product) =>
        FindProduct(product.Text("shortName")) is not { AsksARate: true } || (product.Figure(Rate) is >= 0 and <= 100 and var rate && ReadAmount.Places(rate) <= MostPlacesOfARate);

    public static BlockRow? FindBlock(string subStatus) => Array.Find(Blocks, row => row.SubStatus == subStatus);

    /// <summary>The GL account that the accounts of a currency stand under, in both banks.</summary>
    public static string DepositsOf(string currency) => $"2010-{currency}";

    /// <summary>MG2 R30, the last row: what CR3 left out in a currency is a liability of the bank, on a GL account that the legacy bank does not have.</summary>
    public static GlBalance OfClosedAccounts(MappingCurrency currency, decimal balance) => new($"2040-{currency.Code}", Liability, currency.Code, balance);

    /// <summary>One row for each currency. A GL account that becomes one of the new core keeps its number, and a type of none says that it becomes none.</summary>
    private static IEnumerable<GlRow> GlOf(string code, string side, string? type, bool bringsItsBalance = true) =>
        from currency in MappingCurrency.All
        let number = $"{code}-{currency.Code}"
        select new GlRow(number, currency, side, type is null ? null : new NewGlAccount(number, type, bringsItsBalance));
}

/// <summary>
/// One row of the first table of MG2 R25: the short name of a legacy product, and the product code of the new core. The mapping asks
/// of that product the rate that the legacy one has, but for the corporate ones, about which a migration changes nothing (MG2 R32).
/// </summary>
internal sealed record ProductRow(string ShortName, string ProductCode, bool AsksARate);

/// <summary>One row of the second table of MG2 R25: a short name, the rate that an account has, and the product code that pays it.</summary>
internal sealed record RateRow(string ShortName, decimal Rate, string ProductCode);

/// <summary>
/// One row of the table of MG2 R27 that blocks something: Fineract's sub-status, what it blocks in the bank's words, and the account
/// freeze that it becomes.
/// </summary>
internal sealed record BlockRow(string SubStatus, string Blocks, AccountFreeze Freeze);

/// <summary>
/// One row of the table of MG2 R30 for one currency: a <c>glCode</c>, its currency, the side that raises it, on which a control
/// report gives its figure (LG5 R14), and the GL account of the new core that it becomes, or null for one that holds no entry.
/// </summary>
internal sealed record GlRow(string Code, MappingCurrency Currency, string Side, NewGlAccount? Becomes)
{
    public const string Debit = "debit";

    public const string Credit = "credit";
}

/// <summary>
/// The GL account of the new core that a <c>glCode</c> becomes: its number, its type, and whether it brings its balance by an opening
/// posting of its own, and not by those of the accounts that stand under it.
/// </summary>
internal sealed record NewGlAccount(string Number, string Type, bool BringsItsBalance);
