using System.Diagnostics.CodeAnalysis;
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

    /// <summary>What is wrong with the first field that is outside its form, as a text that names it, or null and the request.</summary>
    /// <param name="fields">The fields of the body. The frame has seen that each is there, and of its JSON type.</param>
    /// <param name="requestId">The request id, when nothing is wrong.</param>
    /// <param name="payment">The content, when nothing is wrong.</param>
    public static string? Problem(IReadOnlyDictionary<string, JsonElement> fields, out RequestId? requestId, out InwardPayment? payment) =>
        throw new NotImplementedException();
}
