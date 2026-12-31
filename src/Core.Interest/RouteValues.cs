using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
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
    public const string ExpectedAmountField = "expectedAmount";
    private const string AmountField = "amount";
    public const string ReasonField = "reason";
    public const string FromBusinessDateField = "fromBusinessDate";
    public const string BusinessDateField = "businessDate";
    public const string FromDateField = "fromDate";
    public const string AfterInterestPaymentIdField = "afterInterestPaymentId";
    public const string AfterInterestWriteOffIdField = "afterInterestWriteOffId";
    public const string CustomerNumberField = "customerNumber";
    public const string HoldsFromDateField = "holdsFromDate";
    public const string TaxNumberField = "taxNumber";
    public const string ChosenRateField = "chosenRate";
    public const string ExemptField = "exempt";
    public const string CurrencyField = "currency";
    public const string FirstMonthField = "firstMonth";
    public const string LastMonthField = "lastMonth";
    private const string AfterAccountNumberField = "afterAccountNumber";
    public const string AfterCustomerNumberField = "afterCustomerNumber";

    private const string DateForm = "yyyy-MM-dd";
    private const string MonthForm = "yyyy-MM";

    /// <summary>The digits of an id at most (PE2 R33, PE6 R27).</summary>
    private const int LongestId = 18;

    /// <summary>What a path has in the place of an account number to read after, to read from the first (PE4 R25).</summary>
    private const string FromTheFirst = "0";

    /// <summary>A field of the body, as a detail names it.</summary>
    public static string Field(string name) => $"The field '{name}'";

    /// <summary>A value of the path, as a detail names it.</summary>
    private static string InPath(string name) => $"The value '{name}' of the path";

    public static OperatorAnswer.Invalid NoRequestId() => new($"{Field(RequestIdField)} is no request id: it is 1 to 35 letters, digits and hyphens.");

    public static OperatorAnswer.Invalid RequestIdOfATakingOn() =>
        new($"{Field(RequestIdField)} begins with {TakingOnRequestIds.Prefix}, as the request ids of a taking on do. Another one is needed.");

    public static OperatorAnswer.Invalid RequestIdOfEod() => new($"{Field(RequestIdField)} begins with {RequestId.PrefixOfEod}, as the request ids of EOD do. Another one is needed.");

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

    /// <summary>What is wrong with the account number of the path to read after, or null and the number. It gives no number for 0, which reads from the first.</summary>
    public static OperatorAnswer.Invalid? AccountToReadAfterProblem(OperatorRequest request, out AccountNumber? after)
    {
        after = null;
        var text = request.Values[AfterAccountNumberField];
        if (text == FromTheFirst)
        {
            return null;
        }

        after = request.Services.GetRequiredService<IAccountNumberRule>().Read(text);
        return after is null ? new($"{InPath(AfterAccountNumberField)} is neither an account number of the bank nor {FromTheFirst}, which reads from the first.") : null;
    }

    /// <summary>
    /// What is wrong with the expected amount of the body, or null and the money: an object with an amount and a currency and nothing else (ADR 0006 point 55), of money
    /// above zero that is no finer than its currency.
    /// </summary>
    public static OperatorAnswer.Invalid? ExpectedAmountProblem(OperatorRequest request, out Money? money)
    {
        money = null;
        var value = request.Fields[ExpectedAmountField];
        string[] members = [AmountField, CurrencyField];
        static string Of(string member) => Field($"{ExpectedAmountField}.{member}");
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

    /// <summary>What is wrong with a customer number of the path, or null and the number.</summary>
    /// <param name="request">The request.</param>
    /// <param name="number">The number.</param>
    /// <param name="name">The name of the value in the path.</param>
    public static OperatorAnswer.Invalid? CustomerInPathProblem(OperatorRequest request, out CustomerNumber? number, string name = CustomerNumberField) =>
        CustomerNumber.TryOf(request.Values[name], out number) ? null : new($"{InPath(name)} is no customer number: it is the letter C and six digits.");

    /// <summary>What is wrong with a date of the path, or null and the date.</summary>
    public static OperatorAnswer.Invalid? DateInPathProblem(OperatorRequest request, string name, out BusinessDate date) => DateProblem(request.Values[name], InPath(name), out date);

    /// <summary>What is wrong with a date of the body, or null and the date.</summary>
    public static OperatorAnswer.Invalid? DateProblem(OperatorRequest request, string name, out BusinessDate date) => DateProblem(TextOf(request, name), Field(name), out date);

    private static OperatorAnswer.Invalid? DateProblem(string? text, string what, out BusinessDate date)
    {
        var isDate = DateOnly.TryParseExact(text, DateForm, CultureInfo.InvariantCulture, DateTimeStyles.None, out var calendarDate);
        date = BusinessDate.FromDateOnly(calendarDate);
        return isDate ? null : new($"{what} is no business date: it is a date of the calendar, written YYYY-MM-DD, in digits.");
    }

    /// <summary>What is wrong with the id of the path to read after, or null and the number. Zero reads from the first.</summary>
    /// <param name="request">The request.</param>
    /// <param name="name">The name of the value in the path.</param>
    /// <param name="ofWhat">What the id is of, as a detail says it.</param>
    /// <param name="after">The number.</param>
    public static OperatorAnswer.Invalid? IdInPathProblem(OperatorRequest request, string name, string ofWhat, out long after)
    {
        after = 0;
        var text = request.Values[name];
        var isNumber = text.Length <= LongestId && (text == "0" || !text.StartsWith('0')) && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out after);
        return isNumber ? null : new($"{InPath(name)} is no {ofWhat} id to read after: it is a whole number from 0, of at most {LongestId} digits, with no zero before it.");
    }

    /// <summary>What is wrong with the currency of the path, or null and the currency.</summary>
    public static OperatorAnswer.Invalid? CurrencyInPathProblem(OperatorRequest request, out Currency? currency) =>
        Currency.TryFromCode(request.Values[CurrencyField], out currency) ? null : new($"{InPath(CurrencyField)} is no currency that the bank has.");

    /// <summary>What is wrong with the two months of the path, or null and the period from the first to the last.</summary>
    public static OperatorAnswer.Invalid? PeriodInPathProblem(OperatorRequest request, out TaxPeriod? period)
    {
        period = null;
        if (MonthProblem(request, FirstMonthField, out var first) is { } ofTheFirst)
        {
            return ofTheFirst;
        }

        if (MonthProblem(request, LastMonthField, out var last) is { } ofTheLast)
        {
            return ofTheLast;
        }

        return TaxPeriod.TryOf(first, last, out period)
            ? null
            : new($"{InPath(FirstMonthField)} is after '{LastMonthField}', or the two are too far apart: a tax report is of 1 to {TaxPeriod.LongestInMonths} months.");
    }

    private static OperatorAnswer.Invalid? MonthProblem(OperatorRequest request, string name, out BusinessDate firstDay)
    {
        var isMonth = DateOnly.TryParseExact(request.Values[name], MonthForm, CultureInfo.InvariantCulture, DateTimeStyles.None, out var month);
        firstDay = BusinessDate.FromDateOnly(month);
        return isMonth ? null : new($"{InPath(name)} is no month of the calendar: it is written YYYY-MM, in digits.");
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

    /// <summary>An unrounded amount, which has eight decimal places on the wire.</summary>
    public static AmountBody Of(UnroundedAmount amount) => new(amount.ToString(), amount.Currency.Code);
}
