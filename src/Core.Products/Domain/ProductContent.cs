using System.Diagnostics.CodeAnalysis;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Products.Domain;

/// <summary>
/// What an operator says of a product when it is opened (PE1 R6 and R7, PE2 R8, PE4 R4, PE5 R4). None of it ever changes: the rates that change later are rate sets
/// beside the first. Two are the same when all of it is.
/// </summary>
public sealed record ProductContent
{
    private ProductContent(
        ProductName name, Currency currency, GlAccountNumber glAccount, bool paysInterest, DayCountWord? dayCount, Tiers? tiers, InterestGlAccounts? interestGlAccounts,
        GlAccountNumber? taxPayable, DormancyPeriod? dormancyPeriod) =>
        (Name, Currency, GlAccount, PaysInterest, DayCount, Tiers, InterestGlAccounts, TaxPayable, DormancyPeriod) =
            (name, currency, glAccount, paysInterest, dayCount, tiers, interestGlAccounts, taxPayable, dormancyPeriod);

    public ProductName Name { get; }

    /// <summary>The currency of the product, and of the accounts under it.</summary>
    public Currency Currency { get; }

    /// <summary>The GL account that the accounts of the product stand under.</summary>
    public GlAccountNumber GlAccount { get; }

    public bool PaysInterest { get; }

    /// <summary>The word of the day count. There exactly when the product pays interest.</summary>
    public DayCountWord? DayCount { get; }

    /// <summary>The tiers of the first rate set. There exactly when the product pays interest.</summary>
    public Tiers? Tiers { get; }

    /// <summary>The GL accounts of its interest (PE2 R8). There when the product pays interest, but for one that was opened before there was any.</summary>
    public InterestGlAccounts? InterestGlAccounts { get; }

    /// <summary>
    /// The GL account of its tax payable (PE4 R4): it holds the tax that was withheld from the interest of its accounts. There when the product pays
    /// interest, but for one that was opened before tax was withheld.
    /// </summary>
    public GlAccountNumber? TaxPayable { get; }

    /// <summary>
    /// After how long an account of it that no customer has used becomes dormant (PE5 R4), or null when it sets none. Whether it pays interest does not
    /// matter to it.
    /// </summary>
    public DormancyPeriod? DormancyPeriod { get; }

    /// <summary>
    /// The content, or false when it is none: one that pays interest has a day count, tiers in its own currency, the GL accounts of its interest and a tax
    /// payable that is neither of the two, and one that pays none has none of them. Either sets a dormancy period or none.
    /// </summary>
    public static bool TryOf(
        ProductName name, Currency currency, GlAccountNumber glAccount, bool paysInterest, DayCountWord? dayCount, Tiers? tiers, InterestGlAccounts? interestGlAccounts,
        GlAccountNumber? taxPayable, DormancyPeriod? dormancyPeriod, [NotNullWhen(true)] out ProductContent? content)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentNullException.ThrowIfNull(glAccount);
        var isWhole = paysInterest
            ? dayCount is not null && tiers?.Currency == currency && interestGlAccounts is not null && taxPayable is not null
                && taxPayable != interestGlAccounts.Expense && taxPayable != interestGlAccounts.Payable
            : dayCount is null && tiers is null && interestGlAccounts is null && taxPayable is null;
        content = isWhole ? new ProductContent(name, currency, glAccount, paysInterest, dayCount, tiers, interestGlAccounts, taxPayable, dormancyPeriod) : null;
        return content is not null;
    }

    /// <summary>The content. Throws when it is none.</summary>
    public static ProductContent Of(
        ProductName name, Currency currency, GlAccountNumber glAccount, bool paysInterest, DayCountWord? dayCount = null, Tiers? tiers = null, InterestGlAccounts? interestGlAccounts = null,
        GlAccountNumber? taxPayable = null, DormancyPeriod? dormancyPeriod = null) =>
        TryOf(name, currency, glAccount, paysInterest, dayCount, tiers, interestGlAccounts, taxPayable, dormancyPeriod, out var content)
            ? content
            : throw new ArgumentException(
                "A product that pays interest has a day count, tiers in its currency, GL accounts of interest and another as its tax payable, and one that pays none has none of them.",
                nameof(paysInterest));

    /// <summary>
    /// The content of a product that the bank has: what makes a new one, or that of a product that pays interest and names no tax payable, as one that was
    /// opened before tax was withheld does (PE4 R4), and with it no GL accounts of interest, as one from before there was interest (PE2 R8).
    /// </summary>
    internal static ProductContent OfTheBank(
        ProductName name, Currency currency, GlAccountNumber glAccount, bool paysInterest, DayCountWord? dayCount, Tiers? tiers, InterestGlAccounts? interestGlAccounts,
        GlAccountNumber? taxPayable, DormancyPeriod? dormancyPeriod) =>
        paysInterest && taxPayable is null
            ? new ProductContent(name, currency, glAccount, paysInterest, dayCount, tiers, interestGlAccounts, null, dormancyPeriod)
            : Of(name, currency, glAccount, paysInterest, dayCount, tiers, interestGlAccounts, taxPayable, dormancyPeriod);
}
