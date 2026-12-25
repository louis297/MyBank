using MyBank.Platform;

namespace MyBank.Core.Interest.WriteOffs;

/// <summary>An interest write-off on the wire.</summary>
internal sealed record WriteOffBody(
    string InterestWriteOffId, string BusinessDate, AmountBody AccruedInterest, AmountBody Amount, string PostingId, string Reason, string WrittenOffBy, string WrittenOffDateTime)
{
    public static WriteOffBody Of(InterestWriteOff writeOff) => new(
        writeOff.Id.ToString(),
        writeOff.Date.ToString(),
        AmountBody.Of(writeOff.AccruedInterest),
        AmountBody.Of(writeOff.Amount),
        writeOff.Posting.ToString(),
        writeOff.Reason.Value,
        writeOff.WrittenOffBy,
        InstantText.Of(writeOff.WrittenOffAt));
}
