using MyBank.Payments.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Payments.Store;

/// <summary>One row of <c>payments.PaymentInstruction</c>: what was received (CH4 R17), never changed.</summary>
public sealed class PaymentInstructionRecord
{
    private decimal _amount;

    public required string PaymentId { get; set; }

    public required string CorporateCustomerId { get; set; }

    public required string InstructionId { get; set; }

    public required string AccountNumber { get; set; }

    public required Currency Currency { get; set; }

    public Money Amount
    {
        get => Money.Of(_amount, Currency);
        set => _amount = Columns.AmountOf(value, Currency);
    }

    public required string PayeeName { get; set; }

    public required string PayeeAccount { get; set; }

    public string? Reference { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }

    /// <summary>The instruction as it was received.</summary>
    public PaymentInstruction Content() =>
        new(CorporateCustomerId, InstructionId, Backends.Port.Domain.AccountNumber.Of(AccountNumber), Amount, new Payee(PayeeName, PayeeAccount), Reference);
}

/// <summary>One row of <c>payments.Booking</c>: a booking that a backend is asked to make, never changed.</summary>
public sealed class BookingRecord
{
    public required string BookingReference { get; set; }

    public required string PaymentId { get; set; }

    public required string Direction { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>One row of <c>payments.PaymentAnswer</c>: the one answer of an instruction (CH4 R21), never changed.</summary>
public sealed class PaymentAnswerRecord
{
    public required string PaymentId { get; set; }

    public required string Answer { get; set; }

    public string? RejectionReason { get; set; }

    public DateTimeOffset AnsweredAt { get; set; }

    public required string AnsweredBy { get; set; }
}

/// <summary>One row of <c>payments.PaymentState</c>: the state of an instruction (CH4 R23), the only row of the four that changes.</summary>
public sealed class PaymentStateRecord
{
    public required string PaymentId { get; set; }

    public required string State { get; set; }

    public DateTimeOffset Since { get; set; }
}
