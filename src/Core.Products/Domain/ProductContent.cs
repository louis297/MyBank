using System.Diagnostics.CodeAnalysis;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Products.Domain;

/// <summary>
/// What an operator says of a product when it is opened (PE1 R6 and R7). None of it ever changes: the rates that change later are rate sets
/// beside the first. Two are the same when all of it is.
/// </summary>
public sealed record ProductContent
{
    private ProductContent(ProductName name, Currency currency, GlAccountNumber glAccount, bool paysInterest, DayCountWord? dayCount, Tiers? tiers, InterestGlAccounts? interestGlAccounts) =>
        (Name, Currency, GlAccount, PaysInterest, DayCount, Tiers, InterestGlAccounts) = (name, currency, glAccount, paysInterest, dayCount, tiers, interestGlAccounts);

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

    /// <summary>The two GL accounts of its interest (PE2 R8).</summary>
    public InterestGlAccounts? InterestGlAccounts { get; }

    /// <summary>
    /// The content, or false when it is none: one that pays interest has a day count, and tiers in its own currency, and one that pays none has
    /// neither.
    /// </summary>
    public static bool TryOf(
        ProductName name, Currency currency, GlAccountNumber glAccount, bool paysInterest, DayCountWord? dayCount, Tiers? tiers, InterestGlAccounts? interestGlAccounts,
        [NotNullWhen(true)] out ProductContent? content)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentNullException.ThrowIfNull(glAccount);
        var isWhole = paysInterest ? dayCount is not null && tiers?.Currency == currency : dayCount is null && tiers is null;
        content = isWhole ? new ProductContent(name, currency, glAccount, paysInterest, dayCount, tiers, interestGlAccounts) : null;
        return content is not null;
    }

    /// <summary>The content. Throws when it is none.</summary>
    public static ProductContent Of(
        ProductName name, Currency currency, GlAccountNumber glAccount, bool paysInterest, DayCountWord? dayCount = null, Tiers? tiers = null, InterestGlAccounts? interestGlAccounts = null) =>
        TryOf(name, currency, glAccount, paysInterest, dayCount, tiers, interestGlAccounts, out var content)
            ? content
            : throw new ArgumentException("A product that pays interest has a day count and tiers in its currency, and one that pays none has neither.", nameof(paysInterest));
}
