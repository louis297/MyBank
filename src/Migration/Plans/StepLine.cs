using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using MyBank.Core.Accounts.Domain;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Plans;

/// <summary>
/// MG8 R16: a line of a plan, read by the forms of LG3 R18 and MG6 R20. It is written from those tables and shares no code with the tooling that writes a plan.
/// </summary>
internal static class StepLine
{
    private const string DatedWord = "dated";

    /// <summary>The step that a line says, or null when the line is in no form of a plan.</summary>
    /// <param name="line">The line, without the line feed at its end.</param>
    /// <param name="accountNumbers">The account number rule of the core.</param>
    public static Step? Read(string line, IAccountNumberRule accountNumbers)
    {
        if (line.Split(' ') is not [var text, var word, .. var fields] || !GeneratorReference.TryOf(text, out var reference))
        {
            return null;
        }

        // A tax number goes to the end of the line, whatever it says.
        if (word == "tax-number")
        {
            return fields is [var owner, .. { Length: > 0 }] && IsCustomer(owner) && !line.EndsWith(' ') ? Of(StepKind.TaxNumber) : null;
        }

        BusinessDate? dated = null;
        if (fields is [.. var before, DatedWord, var day])
        {
            dated = DateOf(day);
            if (dated is null || dated >= reference.Date)
            {
                return null;
            }

            fields = before;
        }

        var step = (word, fields) switch
        {
            ("open-customer", [var customer, "entity" or "person", .. { Length: > 0 } names]) when IsCustomer(customer) && names.All(name => name.Length > 0) => Of(StepKind.OpenCustomer),
            ("open-account", [var account, var customer, { Length: > 0 }]) when IsCustomer(customer) => OfAccount(StepKind.OpenAccount, account),
            ("apply-account", [var account, var customer, { Length: > 0 }]) when IsCustomer(customer) => OfAccount(StepKind.ApplyAccount, account),
            ("deposit", [var account, var amount, var currency]) => OfMoney(StepKind.Deposit, account, amount, currency),
            ("withdrawal", [var account, var amount, var currency]) => OfMoney(StepKind.Withdrawal, account, amount, currency),
            ("hold", [var account, var amount, var currency]) => OfMoney(StepKind.Hold, account, amount, currency),
            ("release", [var account, var named]) => ThatNames(StepKind.Release, account, named),
            ("undo", [var account, var named]) => ThatNames(StepKind.Undo, account, named),
            ("block", [var account, var blocked]) => OfBlock(account, BlockedOf(blocked)),
            ("close", [var account]) => OfAccount(StepKind.Close, account),
            ("close-paid", [var account]) => OfAccount(StepKind.ClosePaid, account),
            ("post-interest", [var account]) => OfAccount(StepKind.PostInterest, account),
            ("change-rate", [{ Length: > 0 }, var rate]) when decimal.TryParse(rate, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _) => Of(StepKind.ChangeRate),
            _ => null,
        };
        return step is null || dated is null ? step : MayBeDated(step.Kind) ? step with { Dated = dated } : null;

        Step Of(StepKind kind) => new() { Reference = reference, Kind = kind };

        Step? OfAccount(StepKind kind, string account) => accountNumbers.Read(account) is { } number && number.Value == account ? Of(kind) with { Account = number } : null;

        Step? OfMoney(StepKind kind, string account, string amount, string currency) =>
            OfAccount(kind, account) is { } step && TryReadMoney(amount, currency, out var money) ? step with { Amount = money } : null;

        Step? OfBlock(string account, BlockedFor? blocked) => blocked is null ? null : OfAccount(StepKind.Block, account) is { } step ? step with { Blocked = blocked } : null;

        Step? ThatNames(StepKind kind, string account, string named) =>
            OfAccount(kind, account) is { } step && GeneratorReference.TryOf(named, out var its) ? step with { Names = its } : null;
    }

    /// <summary>The steps that carry a date of their own (MG6 R20).</summary>
    private static bool MayBeDated(StepKind kind) => kind is StepKind.OpenCustomer or StepKind.OpenAccount or StepKind.Deposit or StepKind.Withdrawal;

    private static bool IsCustomer(string text) => CustomerNumber.TryOf(text, out _);

    private static BusinessDate? DateOf(string text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? BusinessDate.FromDateOnly(date) : null;

    private static BlockedFor? BlockedOf(string word) => word switch
    {
        "all" => BlockedFor.All,
        "debits" => BlockedFor.Debits,
        "credits" => BlockedFor.Credits,
        _ => null,
    };

    /// <summary>An amount above zero, with the decimal places of its currency: no more, and no fewer.</summary>
    private static bool TryReadMoney(string amount, string code, [NotNullWhen(true)] out Money? money)
    {
        money = Currency.TryFromCode(code, out var currency) && Money.TryRead(amount, currency, out var read) && read.Amount > 0 && read.ToString() == amount ? read : null;
        return money is not null;
    }
}
