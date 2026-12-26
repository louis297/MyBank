using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Payments;

/// <summary>An interest payment (PE2 R22, PE4 R20): accrued interest that was paid into its account.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Date">The business date on which it was booked. It paid what had accrued up to the close of the day before.</param>
/// <param name="AccruedInterest">The accrued interest that it paid.</param>
/// <param name="Amount">The money: the accrued interest, rounded.</param>
/// <param name="Posting">Its posting.</param>
/// <param name="OffCycle">Whether an operator asked for it. EOD made it when not.</param>
/// <param name="PaidBy">The name of who asked.</param>
/// <param name="PaidAt">The system time at which it was made.</param>
/// <param name="Withholding">The tax that was withheld from it, or null when the product of the account names no tax payable.</param>
public sealed record InterestPayment(
    InterestPaymentId Id,
    BusinessDate Date,
    UnroundedAmount AccruedInterest,
    Money Amount,
    PostingId Posting,
    bool OffCycle,
    string PaidBy,
    DateTimeOffset PaidAt,
    Withholding? Withholding)
{
    /// <summary>What the customer kept: the money less the tax. The money, when nothing was withheld from it.</summary>
    public Money NetAmount => Withholding is null ? Amount : Amount - Withholding.Tax;

    /// <summary>The interest payment of a row, with that of its withholding, or null when it has none.</summary>
    public static InterestPayment Of(InterestPaymentRecord row, WithholdingRecord? withholding)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new(
            InterestPaymentId.Of(row.InterestPaymentId), row.BusinessDate, row.AccruedInterest, row.Amount, PostingId.Of(row.PostingId), row.OffCycle, row.PaidBy, row.PaidAt,
            withholding is null ? null : Withholding.Of(withholding));
    }
}
