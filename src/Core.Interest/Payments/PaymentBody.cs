using System.Text.Json.Serialization;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Platform;

namespace MyBank.Core.Interest.Payments;

/// <summary>An interest payment on the wire. One that has no withholding has neither <c>tax</c> nor <c>netAmount</c> (PE4 R20).</summary>
internal sealed record PaymentBody(
    string InterestPaymentId,
    string BusinessDate,
    AmountBody AccruedInterest,
    AmountBody Amount,
    string PostingId,
    string Occasion,
    string PaidBy,
    string PaidDateTime,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TaxBody? Tax,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AmountBody? NetAmount)
{
    public static PaymentBody Of(InterestPayment payment) => new(
        payment.Id.ToString(),
        payment.Date.ToString(),
        AmountBody.Of(payment.AccruedInterest),
        AmountBody.Of(payment.Amount),
        payment.Posting.ToString(),
        payment.OffCycle ? "offCycle" : "cycle",
        payment.PaidBy,
        InstantText.Of(payment.PaidAt),
        payment.Withholding is { } withholding ? TaxBody.Of(withholding) : null,
        payment.Withholding is null ? null : AmountBody.Of(payment.NetAmount));
}

/// <summary>A withholding on the wire.</summary>
internal sealed record TaxBody(
    string Treatment,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Rate,
    AmountBody Amount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PostingId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TaxDataNumber)
{
    public static TaxBody Of(Withholding withholding) => new(
        withholding.Treatment.Word(), withholding.Rate?.ToString(), AmountBody.Of(withholding.Tax), withholding.Posting?.ToString(), withholding.TaxData?.Value);
}
