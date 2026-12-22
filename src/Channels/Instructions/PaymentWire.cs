using System.Text.Json.Serialization;
using MyBank.Payments;
using MyBank.Payments.Domain;

namespace MyBank.Channels.Instructions;

/// <summary>The answer to an instruction on the wire: the schema PaymentAnswer of docs/contracts/v1/openapi.yaml, written by hand (CH4 R4 and R5, CH6 R4).</summary>
internal sealed record PaymentAnswerBody(
    string PaymentId,
    string Answer,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RejectionReason)
{
    public static PaymentAnswerBody Of(TakingOutcome.Answered answered) => answered.Answer switch
    {
        PaymentAnswer.Accepted => new(answered.PaymentId, "accepted", null),
        PaymentAnswer.Rejected rejected => new(answered.PaymentId, "rejected", rejected.Reason),
        _ => throw new InvalidOperationException($"The contract has no answer {answered.Answer.GetType().Name}."),
    };
}
