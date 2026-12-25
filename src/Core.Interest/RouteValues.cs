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

    /// <summary>A field of the body, as a detail names it.</summary>
    public static string Field(string name) => $"The field '{name}'";

    public static OperatorAnswer.Invalid NoRequestId() => new($"{Field(RequestIdField)} is no request id: it is 1 to 35 letters, digits and hyphens.");

    public static OperatorAnswer.Invalid NoAccountState() => new(
        $"{Field(AccountStateField)} is no account state: it is one of {string.Join(", ", Enum.GetValues<AccountState>().Select(state => state.Word()))}.");

    public static OperatorAnswer.Invalid NoReason() => new($"{Field(ReasonField)} is no text of 1 to {StatedReason.Longest} characters on one line.");

    public static OperatorAnswer.Invalid NoAccountNumber(string what) => new($"{what} is no account number of the bank.");

    /// <summary>What is wrong with the account number of the body, or null and the number, as the rule of the bank reads it.</summary>
    public static OperatorAnswer.Invalid? AccountProblem(OperatorRequest request, out AccountNumber? number)
    {
        number = request.Services.GetRequiredService<IAccountNumberRule>().Read(TextOf(request, AccountNumberField));
        return number is null ? NoAccountNumber(Field(AccountNumberField)) : null;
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
