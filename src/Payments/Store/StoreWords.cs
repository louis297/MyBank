using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;

namespace MyBank.Payments.Store;

/// <summary>The words of the tables of the payments module (CH4, "Tables"), and their values.</summary>
public static class StoreWords
{
    public const string Received = "received";
    public const string Accepted = "accepted";
    public const string Rejected = "rejected";

    public static string Of(Direction direction) => direction == Direction.Credit ? "credit" : "debit";

    /// <summary>The answer a row holds. The database keeps the words, so another one is a fault and is not guessed at.</summary>
    public static PaymentAnswer AnswerOf(PaymentAnswerRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row switch
        {
            { Answer: Accepted, RejectionReason: null } => new PaymentAnswer.Accepted(),
            { Answer: Rejected, RejectionReason: { } reason } => new PaymentAnswer.Rejected(reason),
            _ => throw new InvalidOperationException($"'{row.Answer}' is no answer of payments.PaymentAnswer, or lacks its reason."),
        };
    }
}
