using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using MyBank.Core.Products.Domain;
using MyBank.Platform.Operator;
using MyBank.Primitives;

namespace MyBank.Core.Products;

/// <summary>
/// How the operator routes of Core.Products read a value, before anything is read from the store, and what they say of one that is outside
/// its form.
/// </summary>
internal static class RouteValues
{
    public const string RequestIdField = "requestId";
    public const string ProductCodeField = "productCode";
    public const string NameField = "name";
    public const string CurrencyField = "currency";
    public const string GlAccountNumberField = "glAccountNumber";
    public const string PaysInterestField = "paysInterest";
    public const string InterestExpenseGlAccountNumberField = "interestExpenseGlAccountNumber";
    public const string InterestPayableGlAccountNumberField = "interestPayableGlAccountNumber";
    public const string TaxPayableGlAccountNumberField = "taxPayableGlAccountNumber";
    public const string DayCountField = "dayCount";
    public const string TiersField = "tiers";
    public const string DormancyPeriodDaysField = "dormancyPeriodDays";
    public const string HoldsFromDateField = "holdsFromDate";
    public const string BusinessDateField = "businessDate";

    private const string FromAmountField = "fromAmount";
    private const string AmountField = "amount";
    private const string AnnualRateField = "annualRate";

    private const string DateForm = "yyyy-MM-dd";

    /// <summary>A field of the body, as a detail names it.</summary>
    public static string Field(string name) => $"The field '{name}'";

    /// <summary>A value of the path, as a detail names it.</summary>
    public static string InPath(string name) => $"The value '{name}' of the path";

    public static OperatorAnswer.Invalid NoRequestId() => new($"{Field(RequestIdField)} is no request id: it is 1 to 35 letters, digits and hyphens.");

    public static OperatorAnswer.Invalid NoProductCode(string what) => new($"{what} is no product code: it is 1 to 20 capital letters, digits and hyphens.");

    public static OperatorAnswer.Invalid NoName() => new($"{Field(NameField)} is no text of 1 to {ProductName.Longest} characters on one line.");

    public static OperatorAnswer.Invalid NoCurrency() => new($"{Field(CurrencyField)} is no currency that the bank has.");

    public static OperatorAnswer.Invalid NoGlAccountNumber(string field = GlAccountNumberField) => new($"{Field(field)} is no GL account number: it is 1 to 20 capital letters, digits and hyphens.");

    public static OperatorAnswer.Invalid NoDayCount() => new($"{Field(DayCountField)} is no word of a day count: it is 1 to 20 small letters and digits.");

    public static OperatorAnswer.Invalid NoDormancyPeriod() =>
        new($"{Field(DormancyPeriodDaysField)} is no dormancy period: it is a whole number of days from {DormancyPeriod.Fewest} to {DormancyPeriod.Most}.");

    /// <param name="what">What holds it.</param>
    public static OperatorAnswer.Invalid NoDate(string what) => new($"{what} is no date: it is a date of the calendar, written YYYY-MM-DD, in digits.");

    public static bool TryDate(string? text, out BusinessDate date)
    {
        var isDate = DateOnly.TryParseExact(text, DateForm, CultureInfo.InvariantCulture, DateTimeStyles.None, out var calendarDate);
        date = BusinessDate.FromDateOnly(calendarDate);
        return isDate;
    }

    /// <summary>What is wrong with the tiers of the body (R10), or null and the tiers.</summary>
    public static OperatorAnswer.Invalid? TiersProblem(OperatorRequest request, out Tiers? tiers)
    {
        tiers = null;
        var read = new List<Tier>();
        foreach (var item in request.Fields[TiersField].EnumerateArray())
        {
            if (TierProblem(item, place: read.Count + 1, out var tier) is { } problem)
            {
                return new(problem);
            }

            read.Add(tier!);
        }

        return Tiers.TryOf(read, out tiers)
            ? null
            : new($"{Field(TiersField)} is no list of tiers: it has 1 to {Tiers.Most} of them, in one currency, the first from zero and each other from above the one before it.");
    }

    /// <summary>The text of a field of the body, or null when it is none.</summary>
    public static string? TextOf(OperatorRequest request, string field) => TextOf(request.Fields[field]);

    /// <summary>What is wrong with an item of the tiers, as a text that names its place, or null and the tier.</summary>
    private static string? TierProblem(JsonElement item, int place, out Tier? tier)
    {
        tier = null;
        string InTier(string name) => $"{Field(name)} of tier {place}";
        string InAmount(string name) => InTier($"{FromAmountField}.{name}");
        if (item.ValueKind != JsonValueKind.Object)
        {
            return $"Tier {place} of the field '{TiersField}' is an object.";
        }

        if (MembersProblem(item, InTier, (FromAmountField, JsonValueKind.Object), (AnnualRateField, JsonValueKind.String)) is { } inTier)
        {
            return inTier;
        }

        var from = item.GetProperty(FromAmountField);
        if (MembersProblem(from, InAmount, (AmountField, JsonValueKind.String), (CurrencyField, JsonValueKind.String)) is { } inAmount)
        {
            return inAmount;
        }

        if (!Currency.TryFromCode(TextOf(from.GetProperty(CurrencyField)), out var currency))
        {
            return $"{InAmount(CurrencyField)} is no currency that the bank has.";
        }

        if (!AnnualRate.TryRead(TextOf(item.GetProperty(AnnualRateField)), out var rate))
        {
            return $"{InTier(AnnualRateField)} is no annual rate: it is a percentage a year from 0 to 100, with at most four decimal places.";
        }

        return Money.TryRead(TextOf(from.GetProperty(AmountField)), currency, out var amount) && Tier.TryOf(amount, rate, out tier)
            ? null
            : $"{InAmount(AmountField)} is no amount in {currency.Code} that is not below zero, with at most {currency.DecimalPlaces} decimal places.";
    }

    /// <summary>
    /// What is wrong with an object that has these members, each of its JSON type, and no other; or null. The frame has seen that none is
    /// there twice.
    /// </summary>
    private static string? MembersProblem(JsonElement value, Func<string, string> field, params (string Name, JsonValueKind Kind)[] members)
    {
        foreach (var member in value.EnumerateObject())
        {
            var its = members.SingleOrDefault(known => member.NameEquals(known.Name));
            if (its.Name is null)
            {
                return $"{field(member.Name)} is not a field of this route.";
            }

            if (member.Value.ValueKind != its.Kind)
            {
                return $"{field(its.Name)} is {(its.Kind == JsonValueKind.String ? "a string" : "an object")}.";
            }
        }

        return members.Where(known => !value.TryGetProperty(known.Name, out _)).Select(known => $"{field(known.Name)} must be there.").FirstOrDefault();
    }

    /// <summary>The text of a string, or null when it is none: an escape such as \ud800 with no second half is JSON, and is no text.</summary>
    private static string? TextOf(JsonElement value)
    {
        try
        {
            return value.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
