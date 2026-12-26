using System.Text.Json.Serialization;
using MyBank.Core.Products.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Products.Reads;

/// <summary>An amount on the wire (ADR 0006 point 55).</summary>
internal sealed record AmountBody(string Amount, string Currency)
{
    public static AmountBody Of(Money money) => new(money.ToString(), money.Currency.Code);
}

/// <summary>A tier on the wire (PE1 R21), the same wherever it is written.</summary>
internal sealed record TierBody(AmountBody FromAmount, string AnnualRate)
{
    public static IReadOnlyList<TierBody> Of(Tiers tiers) => [.. tiers.InOrder.Select(tier => new TierBody(AmountBody.Of(tier.From), tier.Rate.ToString()))];
}

/// <summary>A product on the wire (PE1 R21), with no field that says nothing: by itself with its rate sets, and in the list of every product with none.</summary>
internal sealed record ProductBody(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Outcome,
    string ProductCode,
    string Name,
    string Currency,
    string GlAccountNumber,
    bool PaysInterest,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InterestExpenseGlAccountNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InterestPayableGlAccountNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TaxPayableGlAccountNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DayCount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DormancyPeriodDays,
    string OpenedDate,
    string OpenedBy,
    string OpenedDateTime,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<RateSetBody>? RateSets)
{
    /// <summary>A product in the list of every product.</summary>
    public static ProductBody Of(Product product) => new(
        null,
        product.Code.Value,
        product.Name.Value,
        product.Currency.Code,
        product.GlAccount.Value,
        product.PaysInterest,
        product.InterestGlAccounts?.Expense.Value,
        product.InterestGlAccounts?.Payable.Value,
        product.TaxPayable?.Value,
        product.DayCount?.Value,
        product.DormancyPeriod?.Days,
        product.OpenedOn.ToString(),
        product.OpenedBy,
        InstantText.Of(product.OpenedAt),
        null);

    /// <summary>A product that was asked for by its code.</summary>
    public static ProductBody Of(ProductWithRates its) => Of(its.Product) with { Outcome = "found", RateSets = [.. its.RateSets.Select(RateSetBody.Of)] };
}

/// <summary>A rate set of a product, on the wire. One that was replaced holds on no date, and has no last one.</summary>
internal sealed record RateSetBody(
    int RateSetNumber,
    string HoldsFromDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? HoldsToDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ReplacedBy,
    string SetDate,
    string SetBy,
    string SetDateTime,
    IReadOnlyList<TierBody> Tiers)
{
    public static RateSetBody Of(RateSet rateSet) => new(
        rateSet.Number.Value,
        rateSet.HoldsFrom.ToString(),
        (rateSet.Span as RateSetSpan.HoldsTo)?.LastDate.ToString(),
        (rateSet.Span as RateSetSpan.ReplacedBy)?.Number.Value,
        rateSet.SetOn.ToString(),
        rateSet.SetBy,
        InstantText.Of(rateSet.SetAt),
        TierBody.Of(rateSet.Tiers));
}

/// <summary>What the product that has the code already was opened with, on the wire.</summary>
internal sealed record OpenOtherwiseBody(
    string Outcome,
    string Name,
    string Currency,
    string GlAccountNumber,
    bool PaysInterest,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InterestExpenseGlAccountNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InterestPayableGlAccountNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TaxPayableGlAccountNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DayCount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DormancyPeriodDays,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<TierBody>? Tiers)
{
    public static OpenOtherwiseBody Of(ProductContent content) => new(
        "openOtherwise",
        content.Name.Value,
        content.Currency.Code,
        content.GlAccount.Value,
        content.PaysInterest,
        content.InterestGlAccounts?.Expense.Value,
        content.InterestGlAccounts?.Payable.Value,
        content.TaxPayable?.Value,
        content.DayCount?.Value,
        content.DormancyPeriod?.Days,
        content.Tiers is { } tiers ? TierBody.Of(tiers) : null);
}

/// <summary>The rates of a product on a date, on the wire. For one that pays no interest nothing comes after the word that says so.</summary>
internal sealed record RatesBody(
    string Outcome,
    string ProductCode,
    string BusinessDate,
    string Currency,
    bool PaysInterest,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InterestExpenseGlAccountNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InterestPayableGlAccountNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TaxPayableGlAccountNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DayCount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Days,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DaysInYear,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RateSetNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? HoldsFromDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<TierBody>? Tiers)
{
    public static RatesBody Of(ProductRates rates, BusinessDate date) => new(
        "found",
        rates.Product.Value,
        date.ToString(),
        rates.Currency.Code,
        rates.PaysInterest,
        rates.Interest?.GlAccounts?.Expense.Value,
        rates.Interest?.GlAccounts?.Payable.Value,
        rates.Interest?.TaxPayable?.Value,
        rates.Interest?.DayCount.Value,
        rates.Interest?.YearPart.Days,
        rates.Interest?.YearPart.DaysInYear,
        rates.Interest?.RateSet.Value,
        rates.Interest?.HoldsFrom.ToString(),
        rates.Interest is { } interest ? TierBody.Of(interest.Tiers) : null);
}
