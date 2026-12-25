using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.WriteOffs;

/// <summary>An interest write-off (PE6 R19): accrued interest below zero that the bank gave up.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Date">The business date on which it was booked.</param>
/// <param name="AccruedInterest">The accrued interest that it wrote off, below zero.</param>
/// <param name="Amount">The money: the accrued interest, rounded, without its sign.</param>
/// <param name="Posting">Its posting.</param>
/// <param name="Reason">Why, in the words of who asked.</param>
/// <param name="WrittenOffBy">The name of who asked.</param>
/// <param name="WrittenOffAt">The system time at which it was made.</param>
public sealed record InterestWriteOff(
    InterestWriteOffId Id,
    BusinessDate Date,
    UnroundedAmount AccruedInterest,
    Money Amount,
    PostingId Posting,
    StatedReason Reason,
    string WrittenOffBy,
    DateTimeOffset WrittenOffAt)
{
    /// <summary>The interest write-off of a row.</summary>
    public static InterestWriteOff Of(InterestWriteOffRecord row) => new(
        InterestWriteOffId.Of(row.InterestWriteOffId), row.BusinessDate, row.AccruedInterest, row.Amount, PostingId.Of(row.PostingId), StatedReason.Of(row.Reason), row.WrittenOffBy, row.WrittenOffAt);
}
