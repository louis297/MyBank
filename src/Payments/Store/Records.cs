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

/// <summary>
/// One row of <c>payments.Booking</c>: a booking that a backend is asked to make, never changed. It is for an instruction
/// or for an inward payment, and for one of the two exactly (CH5 R26).
/// </summary>
public sealed class BookingRecord
{
    public required string BookingReference { get; set; }

    /// <summary>The instruction: its debit, or the credit that sends it back.</summary>
    public string? PaymentId { get; set; }

    /// <summary>The inward payment.</summary>
    public string? InwardPaymentId { get; set; }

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

/// <summary>One row of <c>payments.PaymentState</c>: the state of an instruction (CH4 R23, CH5 R13). It changes.</summary>
public sealed class PaymentStateRecord
{
    public required string PaymentId { get; set; }

    public required string State { get; set; }

    public DateTimeOffset Since { get; set; }

    /// <summary>The window that sent the payment. There from <c>sent</c> on.</summary>
    public int? WindowNumber { get; set; }
}

/// <summary>One row of <c>payments.SettlementWindow</c>: a settlement window that an operator asked for (CH5 R11). Its state changes.</summary>
public sealed class SettlementWindowRecord
{
    public int WindowNumber { get; set; }

    public required string RequestId { get; set; }

    public required string RequestedBy { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public required string State { get; set; }

    public DateTimeOffset? CutOffAt { get; set; }

    public DateTimeOffset? SettledAt { get; set; }
}

/// <summary>One row of <c>payments.InwardPayment</c>: what an operator injected (CH5 R10), never changed.</summary>
public sealed class InwardPaymentRecord
{
    private decimal _amount;

    public required string InwardPaymentId { get; set; }

    public required string RequestId { get; set; }

    public required string AccountNumber { get; set; }

    public required Currency Currency { get; set; }

    public Money Amount
    {
        get => Money.Of(_amount, Currency);
        set => _amount = Columns.AmountOf(value, Currency);
    }

    public required string PayerName { get; set; }

    public required string PayerAccount { get; set; }

    public string? Reference { get; set; }

    public required string InjectedBy { get; set; }

    public DateTimeOffset InjectedAt { get; set; }

    /// <summary>The content as it was injected.</summary>
    public InwardPayment Content() =>
        new(Backends.Port.Domain.AccountNumber.Of(AccountNumber), Amount, new Payer(PayerName, PayerAccount), Reference);
}

/// <summary>One row of <c>payments.OutwardReturn</c>: that an outward payment comes back, and why (CH5 R12), never changed.</summary>
public sealed class OutwardReturnRecord
{
    public required string PaymentId { get; set; }

    public required string RequestId { get; set; }

    public required string ReturnReason { get; set; }

    public required string RequestedBy { get; set; }

    public DateTimeOffset RequestedAt { get; set; }
}

/// <summary>One row of <c>payments.ClearingBooking</c>: a booking that waits for a settlement window, or waited for one (CH5 R13). It changes.</summary>
public sealed class ClearingBookingRecord
{
    public required string BookingReference { get; set; }

    public required string State { get; set; }

    /// <summary>The window whose batch the booking is in. There from <c>settling</c> on.</summary>
    public int? WindowNumber { get; set; }

    public DateTimeOffset Since { get; set; }
}
