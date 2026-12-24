using System.Globalization;
using System.Text.Json;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform.Operator;
using MyBank.Primitives;

namespace MyBank.Core.Ledger;

/// <summary>
/// How the operator routes of the ledger read a value, before anything is read from the store, and what they say of one that is outside
/// its form.
/// </summary>
internal static class RouteValues
{
    public const string BusinessDateField = "businessDate";
    public const string CurrencyField = "currency";
    public const string GlAccountNumberField = "glAccountNumber";

    public const string DateForm = "yyyy-MM-dd";
    private const string FormOfADate = "it is a date of the calendar, written YYYY-MM-DD, in digits.";

    /// <summary>A field of the body, as a detail names it.</summary>
    public static string Field(string name) => $"The field '{name}'";

    /// <summary>A value of the path, as a detail names it.</summary>
    public static string InPath(string name) => $"The value '{name}' of the path";

    /// <param name="what">What holds it.</param>
    /// <param name="kind">Which date it was to be.</param>
    public static OperatorAnswer.Invalid NoDate(string what, string kind = "business date") => new($"{what} is no {kind}: {FormOfADate}");

    public static OperatorAnswer.Invalid NoGlAccountNumber(string what) => new($"{what} is no GL account number: it is 1 to 20 capital letters, digits and hyphens.");

    public static OperatorAnswer.Invalid NoCurrency(string what) => new($"{what} is no currency that the bank has.");

    public static bool TryDate(string? text, out BusinessDate date)
    {
        var isDate = DateOnly.TryParseExact(text, DateForm, CultureInfo.InvariantCulture, DateTimeStyles.None, out var calendarDate);
        date = BusinessDate.FromDateOnly(calendarDate);
        return isDate;
    }

    /// <summary>The value whose word this is, matched exactly, or null.</summary>
    public static T? ValueOf<T>(string? text, Func<T, string> word)
        where T : struct, Enum => Enum.GetValues<T>().Cast<T?>().SingleOrDefault(value => string.Equals(word(value!.Value), text, StringComparison.Ordinal));

    /// <summary>The text of a field of the body, or null when it is none.</summary>
    public static string? TextOf(OperatorRequest request, string field) => TextOf(request.Fields[field]);

    /// <summary>The text of a string, or null when it is none: an escape such as \ud800 with no second half is JSON, and is no text.</summary>
    public static string? TextOf(JsonElement value)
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

/// <summary>An amount on the wire (ADR 0006 point 55).</summary>
internal sealed record AmountBody(string Amount, string Currency)
{
    public static AmountBody Of(Money money) => new(money.ToString(), money.Currency.Code);
}
