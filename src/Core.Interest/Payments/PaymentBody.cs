using MyBank.Platform;

namespace MyBank.Core.Interest.Payments;

/// <summary>An interest payment on the wire.</summary>
internal sealed record PaymentBody(
    string InterestPaymentId, string BusinessDate, AmountBody AccruedInterest, AmountBody Amount, string PostingId, string Occasion, string PaidBy, string PaidDateTime)
{
    public static PaymentBody Of(InterestPayment payment) => new(
        payment.Id.ToString(),
        payment.Date.ToString(),
        AmountBody.Of(payment.AccruedInterest),
        AmountBody.Of(payment.Amount),
        payment.Posting.ToString(),
        payment.OffCycle ? "offCycle" : "cycle",
        payment.PaidBy,
        InstantText.Of(payment.PaidAt));
}
