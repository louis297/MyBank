using System.Text.Json;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Primitives;

namespace MyBank.Payments.Clearing;

/// <summary>The form of a request to inject an inward payment (CH5 R9), looked at before anything is read from the store.</summary>
public static class InwardPaymentForm
{
    public const string RequestIdField = "requestId";
    public const string AccountNumberField = "accountNumber";
    public const string AmountField = "amount";
    public const string PayerField = "payer";
    public const string ReferenceField = "reference";

    /// <summary>What is wrong with a request id, as a text that names the field. Each of the three requests has one.</summary>
    public const string NoRequestId = $"The field '{RequestIdField}' is no request id: it is 1 to 35 characters, each a letter, a digit or a hyphen.";

    /// <summary>What is wrong with the first field that is outside its form, as a text that names it, or null and the request.</summary>
    /// <param name="fields">The fields of the body. The frame has seen that each is there, and of its JSON type.</param>
    /// <param name="requestId">The request id, when nothing is wrong.</param>
    /// <param name="payment">The content, when nothing is wrong.</param>
    public static string? Problem(IReadOnlyDictionary<string, JsonElement> fields, out RequestId? requestId, out InwardPayment? payment)
    {
        ArgumentNullException.ThrowIfNull(fields);
        (requestId, payment) = (null, null);
        if (!RequestId.TryOf(TextOf(fields[RequestIdField]), out var id))
        {
            return NoRequestId;
        }

        if (!AccountNumber.TryOf(TextOf(fields[AccountNumberField]), out var account))
        {
            return $"The field '{AccountNumberField}' is no account number: it is written BB-bbbb-AAAAAAA-SSS, in digits.";
        }

        if (MembersProblem(fields[AmountField], AmountField, "amount", "currency") is { } inAmount)
        {
            return inAmount;
        }

        if (!Currency.TryFromCode(TextOf(fields[AmountField].GetProperty("currency")), out var currency))
        {
            return $"The field '{AmountField}.currency' is no currency that the bank has.";
        }

        if (!Money.TryRead(TextOf(fields[AmountField].GetProperty("amount")), currency, out var amount) || amount <= Money.Zero(currency))
        {
            return $"The field '{AmountField}.amount' is no amount above zero in {currency.Code}, with at most {currency.DecimalPlaces} decimal places.";
        }

        if (MembersProblem(fields[PayerField], PayerField, "name", "account") is { } inPayer)
        {
            return inPayer;
        }

        var name = TextOf(fields[PayerField].GetProperty("name"));
        var payerAccount = TextOf(fields[PayerField].GetProperty("account"));
        var hasReference = fields.TryGetValue(ReferenceField, out var field);
        var reference = hasReference ? TextOf(field) : null;
        if (name is null || !ContractText.IsText(name, 140))
        {
            return NoText($"{PayerField}.name", 140);
        }

        if (payerAccount is null || !ContractText.IsText(payerAccount, 34))
        {
            return NoText($"{PayerField}.account", 34);
        }

        if (hasReference && (reference is null || !ContractText.IsText(reference, 140)))
        {
            return NoText(ReferenceField, 140);
        }

        (requestId, payment) = (id, new InwardPayment(account, amount, new Payer(name, payerAccount), reference));
        return null;
    }

    private static string NoText(string field, int longest) => $"The field '{field}' is no text of 1 to {longest} characters on one line.";

    /// <summary>What is wrong with an object that has two strings by these names and no other member, or null.</summary>
    private static string? MembersProblem(JsonElement value, string field, string first, string second)
    {
        foreach (var member in value.EnumerateObject())
        {
            if (!member.NameEquals(first) && !member.NameEquals(second))
            {
                return $"The field '{field}.{NameOf(member)}' is not a field of this route.";
            }

            if (member.Value.ValueKind != JsonValueKind.String)
            {
                return $"The field '{field}.{NameOf(member)}' is a string.";
            }
        }

        foreach (var name in new[] { first, second })
        {
            if (!value.TryGetProperty(name, out _))
            {
                return $"The field '{field}.{name}' must be there.";
            }
        }

        return null;
    }

    /// <summary>The text of a string, or null when it is none: an escape such as \ud800 with no second half is JSON, and is no text.</summary>
    internal static string? TextOf(JsonElement value)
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

    private static string NameOf(JsonProperty member)
    {
        try
        {
            return member.Name;
        }
        catch (InvalidOperationException)
        {
            return "?";
        }
    }
}
