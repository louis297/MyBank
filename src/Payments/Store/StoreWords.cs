using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;

namespace MyBank.Payments.Store;

/// <summary>The words of the tables of the payments module (CH4, "Tables"), and their values.</summary>
public static class StoreWords
{
    public const string Received = "received";
    public const string Accepted = "accepted";
    public const string Rejected = "rejected";

    /// <summary>From here on, the states of CH5 R13. An instruction that a window took.</summary>
    public const string Sent = "sent";

    /// <summary>An instruction that came back.</summary>
    public const string Returned = "returned";

    /// <summary>A clearing booking that waits for a window.</summary>
    public const string Waiting = "waiting";

    /// <summary>A clearing booking that is in a batch and not booked yet, and a window that is cut off and not settled yet.</summary>
    public const string Settling = "settling";

    /// <summary>A clearing booking that the backend has made.</summary>
    public const string Booked = "booked";

    /// <summary>From here on, the states of CH6 R14, of which <see cref="Booked"/> is one. A return debit that a backend is asked for.</summary>
    public const string Asking = "asking";

    /// <summary>A return debit, or a clearing booking (CH10 R13), that the backend refused.</summary>
    public const string Refused = "refused";

    /// <summary>A window that is recorded, and not cut off yet.</summary>
    public const string Requested = "requested";

    /// <summary>A window of which no credit is still to be booked.</summary>
    public const string Settled = "settled";

    public static string Of(Direction direction) => direction == Direction.Credit ? "credit" : "debit";

    /// <summary>The direction a row holds. The database keeps the words.</summary>
    public static Direction DirectionOf(string word) => word switch
    {
        "credit" => Direction.Credit,
        "debit" => Direction.Debit,
        _ => throw new InvalidOperationException($"'{word}' is no direction of payments.Booking."),
    };

    /// <summary>
    /// The words of a state and of the one that is to follow it. Throws when it may not follow (CH5 R13, CH6 R14), so no write of a
    /// state goes back.
    /// </summary>
    public static (string From, string To) Step(InstructionState from, InstructionState to) => Step(from, to, ClearingStates.MayFollow(from, to));

    /// <inheritdoc cref="Step(InstructionState, InstructionState)"/>
    public static (string From, string To) Step(ClearingBookingState from, ClearingBookingState to) => Step(from, to, ClearingStates.MayFollow(from, to));

    /// <inheritdoc cref="Step(InstructionState, InstructionState)"/>
    public static (string From, string To) Step(WindowState from, WindowState to) => Step(from, to, ClearingStates.MayFollow(from, to));

    /// <inheritdoc cref="Step(InstructionState, InstructionState)"/>
    public static (string From, string To) Step(ReturnDebitState from, ReturnDebitState to) => Step(from, to, ClearingStates.MayFollow(from, to));

    private static (string From, string To) Step<T>(T from, T to, bool mayFollow)
        where T : struct, Enum => mayFollow
            ? (from.ToString().ToLowerInvariant(), to.ToString().ToLowerInvariant())
            : throw new InvalidOperationException($"The state {to} may not follow {from}.");

    /// <summary>The word of a reason for which a backend refuses a booking (CH10 R5): the words of the refusal reasons of the tables.</summary>
    public static string Of(RefusalReason reason) => reason switch
    {
        RefusalReason.InsufficientFunds => "insufficientFunds",
        RefusalReason.AccountClosed => "accountClosed",
        RefusalReason.AccountBlocked => "accountBlocked",
        RefusalReason.UnknownAccount => "unknownAccount",
        RefusalReason.CurrencyDiffers => "currencyDiffers",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "The store has no word for this reason."),
    };

    public static string Of(Answerer answerer) => answerer == Answerer.Request ? "request" : "completion";

    /// <summary>The word of an answer, and its reason when it is a rejection.</summary>
    public static (string Word, string? Reason) Of(PaymentAnswer answer) => answer switch
    {
        PaymentAnswer.Accepted => (Accepted, null),
        PaymentAnswer.Rejected rejected => (Rejected, rejected.Reason),
        _ => throw new InvalidOperationException("An answer is accepted or rejected."),
    };

    /// <summary>The row of an answer (CH4 R21).</summary>
    public static PaymentAnswerRecord RowOf(string paymentId, PaymentAnswer answer, Answerer answerer, DateTimeOffset at)
    {
        var (word, reason) = Of(answer);
        return new PaymentAnswerRecord { PaymentId = paymentId, Answer = word, RejectionReason = reason, AnsweredAt = at, AnsweredBy = Of(answerer) };
    }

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
