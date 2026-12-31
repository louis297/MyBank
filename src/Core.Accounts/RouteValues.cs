using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Platform.Operator;
using MyBank.Primitives;

namespace MyBank.Core.Accounts;

/// <summary>
/// How the operator routes of Core.Accounts read a value, before anything is read from the store, and what they say of one that is outside
/// its form.
/// </summary>
internal static class RouteValues
{
    public const string RequestIdField = "requestId";
    public const string CustomerKindField = "customerKind";
    public const string NameField = "name";
    public const string CustomerNumberField = "customerNumber";
    public const string CurrencyField = "currency";
    public const string ProductCodeField = "productCode";
    public const string GlAccountNumberField = "glAccountNumber";
    public const string AccountNumberField = "accountNumber";
    public const string AmountField = "amount";
    public const string ValueDateField = "valueDate";
    public const string BusinessDateField = "businessDate";

    private const string DateForm = "yyyy-MM-dd";

    /// <summary>A field of the body, as a detail names it.</summary>
    public static string Field(string name) => $"The field '{name}'";

    /// <summary>A value of the path, as a detail names it.</summary>
    public static string InPath(string name) => $"The value '{name}' of the path";

    public static OperatorAnswer.Invalid NoRequestId() => new($"{Field(RequestIdField)} is no request id: it is 1 to 35 letters, digits and hyphens.");

    /// <summary>
    /// What is wrong with the request id of the body, or null and the id. One of a taking on is refused (MG3 R20): were an operator to use it first, the core could
    /// not take on what it is for.
    /// </summary>
    public static OperatorAnswer.Invalid? RequestIdProblem(OperatorRequest request, out RequestId? id)
    {
        if (!RequestId.TryOf(TextOf(request, RequestIdField), out id))
        {
            return NoRequestId();
        }

        return id.IsOfATakingOn
            ? new($"{Field(RequestIdField)} begins with {TakingOnRequestIds.Prefix}, as the request ids of a taking on do. Another one is needed.")
            : null;
    }

    public static OperatorAnswer.Invalid NoCustomerKind() => new(
        $"{Field(CustomerKindField)} is no customer kind: it is one of {string.Join(", ", Enum.GetValues<CustomerKind>().Select(kind => kind.Word()))}.");

    public static OperatorAnswer.Invalid NoName() => new($"{Field(NameField)} is no text of 1 to {CustomerName.Longest} characters on one line.");

    public static OperatorAnswer.Invalid NoCustomerNumber(string what) => new($"{what} is no customer number: it is the letter C and six digits.");

    public static OperatorAnswer.Invalid NoProductCode() => new($"{Field(ProductCodeField)} is no product code: it is 1 to 20 capital letters, digits and hyphens.");

    public static OperatorAnswer.Invalid NoGlAccountNumber() => new($"{Field(GlAccountNumberField)} is no GL account number: it is 1 to 20 capital letters, digits and hyphens.");

    public static OperatorAnswer.Invalid NoAccountNumber(string what) => new($"{what} is no account number of the bank.");

    /// <param name="what">What holds it.</param>
    /// <param name="kind">Which date it was to be.</param>
    public static OperatorAnswer.Invalid NoDate(string what, string kind) => new($"{what} is no {kind}: it is a date of the calendar, written YYYY-MM-DD, in digits.");

    public static bool TryDate(string? text, out BusinessDate date)
    {
        var isDate = DateOnly.TryParseExact(text, DateForm, CultureInfo.InvariantCulture, DateTimeStyles.None, out var calendarDate);
        date = BusinessDate.FromDateOnly(calendarDate);
        return isDate;
    }

    /// <summary>What is wrong with an account number of the body, or null and the number, as the rule of the bank reads it.</summary>
    public static OperatorAnswer.Invalid? AccountProblem(OperatorRequest request, string field, out AccountNumber? number)
    {
        number = request.Services.GetRequiredService<IAccountNumberRule>().Read(TextOf(request, field));
        return number is null ? NoAccountNumber(Field(field)) : null;
    }

    /// <summary>What is wrong with the value date of the body, or null and the date, or none when the body has none (CL4 R14).</summary>
    public static OperatorAnswer.Invalid? ValueDateProblem(OperatorRequest request, out BusinessDate? valueDate)
    {
        valueDate = null;
        if (!request.Fields.ContainsKey(ValueDateField))
        {
            return null;
        }

        if (!TryDate(TextOf(request, ValueDateField), out var date))
        {
            return NoDate(Field(ValueDateField), "value date");
        }

        valueDate = date;
        return null;
    }

    /// <summary>
    /// What is wrong with the amount of the body, or null and the money: an object with an amount and a currency and nothing else (ADR 0006
    /// point 55), of money above zero that is no finer than its currency.
    /// </summary>
    public static OperatorAnswer.Invalid? AmountProblem(OperatorRequest request, out Money? money)
    {
        money = null;
        var value = request.Fields[AmountField];
        string[] members = [AmountField, CurrencyField];
        static string Of(string member) => Field($"{AmountField}.{member}");
        foreach (var member in value.EnumerateObject())
        {
            if (!members.Any(member.NameEquals))
            {
                return new($"{Of(member.Name)} is not a field of this route.");
            }

            if (member.Value.ValueKind != JsonValueKind.String)
            {
                return new($"{Of(member.Name)} is a string.");
            }
        }

        if (members.FirstOrDefault(member => !value.TryGetProperty(member, out _)) is { } missing)
        {
            return new($"{Of(missing)} must be there.");
        }

        if (!Currency.TryFromCode(TextOf(value.GetProperty(CurrencyField)), out var currency))
        {
            return new($"{Of(CurrencyField)} is no currency that the bank has.");
        }

        return Money.TryRead(TextOf(value.GetProperty(AmountField)), currency, out money) && money > Money.Zero(currency)
            ? null
            : new($"{Of(AmountField)} is no amount above zero in {currency.Code}, with at most {currency.DecimalPlaces} decimal places.");
    }

    /// <summary>The text of a field of the body, or null when it is none.</summary>
    public static string? TextOf(OperatorRequest request, string field) => TextOf(request.Fields[field]);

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

/// <summary>An amount on the wire, with its own sign.</summary>
internal sealed record AmountBody(string Amount, string Currency)
{
    public static AmountBody Of(Money money) => new(money.ToString(), money.Currency.Code);
}
