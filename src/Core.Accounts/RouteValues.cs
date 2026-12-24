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
    public const string GlAccountNumberField = "glAccountNumber";
    public const string AccountNumberField = "accountNumber";

    /// <summary>A field of the body, as a detail names it.</summary>
    public static string Field(string name) => $"The field '{name}'";

    /// <summary>A value of the path, as a detail names it.</summary>
    public static string InPath(string name) => $"The value '{name}' of the path";

    public static OperatorAnswer.Invalid NoRequestId() => new($"{Field(RequestIdField)} is no request id: it is 1 to 35 letters, digits and hyphens.");

    public static OperatorAnswer.Invalid NoCustomerKind() => new(
        $"{Field(CustomerKindField)} is no customer kind: it is one of {string.Join(", ", Enum.GetValues<CustomerKind>().Select(kind => kind.Word()))}.");

    public static OperatorAnswer.Invalid NoName() => new($"{Field(NameField)} is no text of 1 to {CustomerName.Longest} characters on one line.");

    public static OperatorAnswer.Invalid NoCustomerNumber(string what) => new($"{what} is no customer number: it is the letter C and six digits.");

    public static OperatorAnswer.Invalid NoCurrency() => new($"{Field(CurrencyField)} is no currency that the bank has.");

    public static OperatorAnswer.Invalid NoGlAccountNumber() => new($"{Field(GlAccountNumberField)} is no GL account number: it is 1 to 20 capital letters, digits and hyphens.");

    public static OperatorAnswer.Invalid NoAccountNumber(string what) => new($"{what} is no account number of the bank.");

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
}
