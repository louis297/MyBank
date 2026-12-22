using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;

namespace MyBank.Payments.Store;

/// <summary>The words of the tables of the payments module (CH4, "Tables"), and their values.</summary>
public static class StoreWords
{
    public const string Received = "received";
    public const string Accepted = "accepted";
    public const string Rejected = "rejected";

    /// <summary>The first state of a clearing booking (CH5 R13): it waits for a window.</summary>
    public const string Waiting = "waiting";

    /// <summary>The first state of a window (CH5 R13): it is recorded, and not cut off yet.</summary>
    public const string Requested = "requested";

    /// <summary>The state of a clearing booking that the backend has made.</summary>
    public const string Booked = "booked";

    public static string Of(Direction direction) => direction == Direction.Credit ? "credit" : "debit";

    /// <summary>The direction a row holds. The database keeps the words.</summary>
    public static Direction DirectionOf(string word) => word switch
    {
        "credit" => Direction.Credit,
        "debit" => Direction.Debit,
        _ => throw new InvalidOperationException($"'{word}' is no direction of payments.Booking."),
    };

    public static string Of(Answerer answerer) => answerer == Answerer.Request ? "request" : "completion";

    /// <summary>The word of an answer, and its reason when it is a rejection.</summary>
    public static (string Word, string? Reason) Of(PaymentAnswer answer) => answer switch
    {
        PaymentAnswer.Accepted => (Accepted, null),
        PaymentAnswer.Rejected rejected => (Rejected, rejected.Reason),
        _ => throw new InvalidOperationException("An answer is accepted or rejected."),
    };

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
