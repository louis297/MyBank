using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Platform.Operator;
using MyBank.Primitives;

namespace MyBank.Core.Interest;

/// <summary>
/// How the operator routes of Core.Interest read a value, before anything is read from the store, and what they say of one that is outside
/// its form.
/// </summary>
internal static class RouteValues
{
    public const string RequestIdField = "requestId";
    public const string AccountNumberField = "accountNumber";
    public const string AccountStateField = "accountState";
    public const string ReasonField = "reason";
    public const string FromBusinessDateField = "fromBusinessDate";
    public const string AfterInterestPaymentIdField = "afterInterestPaymentId";

    private const string DateForm = "yyyy-MM-dd";

    /// <summary>The digits of an interest payment id at most (PE2 R33).</summary>
    private const int LongestId = 18;

    /// <summary>A field of the body, as a detail names it.</summary>
    public static string Field(string name) => $"The field '{name}'";

    /// <summary>A value of the path, as a detail names it.</summary>
    private static string InPath(string name) => $"The value '{name}' of the path";

    public static OperatorAnswer.Invalid NoRequestId() => new($"{Field(RequestIdField)} is no request id: it is 1 to 35 letters, digits and hyphens.");

    public static OperatorAnswer.Invalid NoAccountState() => new(
        $"{Field(AccountStateField)} is no account state: it is one of {string.Join(", ", Enum.GetValues<AccountState>().Select(state => state.Word()))}.");

    public static OperatorAnswer.Invalid NoReason() => new($"{Field(ReasonField)} is no text of 1 to {StatedReason.Longest} characters on one line.");

    private static OperatorAnswer.Invalid NoAccountNumber(string what) => new($"{what} is no account number of the bank.");

    /// <summary>What is wrong with the account number of the body, or null and the number, as the rule of the bank reads it.</summary>
    public static OperatorAnswer.Invalid? AccountProblem(OperatorRequest request, out AccountNumber? number)
    {
        number = request.Services.GetRequiredService<IAccountNumberRule>().Read(TextOf(request, AccountNumberField));
        return number is null ? NoAccountNumber(Field(AccountNumberField)) : null;
    }

    /// <summary>What is wrong with the account number of the path, or null and the number, as the rule of the bank reads it.</summary>
    public static OperatorAnswer.Invalid? AccountInPathProblem(OperatorRequest request, out AccountNumber? number)
    {
        number = request.Services.GetRequiredService<IAccountNumberRule>().Read(request.Values[AccountNumberField]);
        return number is null ? NoAccountNumber(InPath(AccountNumberField)) : null;
    }

    /// <summary>What is wrong with the date of the path, or null and the date.</summary>
    public static OperatorAnswer.Invalid? DateInPathProblem(OperatorRequest request, out BusinessDate date)
    {
        var isDate = DateOnly.TryParseExact(request.Values[FromBusinessDateField], DateForm, CultureInfo.InvariantCulture, DateTimeStyles.None, out var calendarDate);
        date = BusinessDate.FromDateOnly(calendarDate);
        return isDate ? null : new($"{InPath(FromBusinessDateField)} is no business date: it is a date of the calendar, written YYYY-MM-DD, in digits.");
    }

    /// <summary>What is wrong with the interest payment id of the path to read after, or null and the number. Zero reads from the first.</summary>
    public static OperatorAnswer.Invalid? IdInPathProblem(OperatorRequest request, out long after)
    {
        var text = request.Values[AfterInterestPaymentIdField];
        after = 0;
        var isId = text.Length <= LongestId && (text == "0" || !text.StartsWith('0')) && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out after);
        return isId
            ? null
            : new($"{InPath(AfterInterestPaymentIdField)} is no interest payment id to read after: it is a whole number from 0, of at most {LongestId} digits, with no zero before it.");
    }

    /// <summary>The text of a field of the body, or null when it is none: an escape such as \ud800 with no second half is JSON, and is no text.</summary>
    public static string? TextOf(OperatorRequest request, string field)
    {
        try
        {
            return request.Fields[field].GetString();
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

    /// <summary>An unrounded amount, which has eight decimal places on the wire.</summary>
    public static AmountBody Of(UnroundedAmount amount) => new(amount.ToString(), amount.Currency.Code);
}
