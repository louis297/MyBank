using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Payments;

/// <summary>How any interest payment is made (PE2 R22): its bank posting, and what is written beside it in the same transaction.</summary>
internal static class PaymentWriting
{
    /// <summary>The bank posting that pays an account: a credit of the account, against the interest payable of its product.</summary>
    /// <param name="date">The business date on which it is booked.</param>
    /// <param name="account">The account.</param>
    /// <param name="money">What it pays: the accrued interest, rounded.</param>
    /// <param name="ofItsProduct">The GL accounts of interest of the product of the account.</param>
    public static BankPosting PostingOf(BusinessDate date, AccountId account, Money money, InterestGlAccounts ofItsProduct) =>
        BankPosting.Of(InterestReferences.OfAPayment(date, account), PostingKind.Interest, account, Side.Credit, money, ofItsProduct.Payable);

    /// <summary>Adds the interest payment of a bank posting that was posted, and takes the accrued interest of its interest row to zero. What the rounding left is dropped.</summary>
    /// <param name="context">The context of the transaction in which it was posted.</param>
    /// <param name="row">The interest row of the account, as it stood when the money was worked out.</param>
    /// <param name="money">What was paid.</param>
    /// <param name="posted">The posting.</param>
    /// <param name="offCycle">Whether an operator asked for it.</param>
    /// <param name="paidBy">Who asked.</param>
    /// <param name="paidAt">The system time.</param>
    public static InterestPaymentRecord Pay(
        this InterestDbContext context, AccruedInterestRecord row, Money money, BankPostingAnswer.Posted posted, bool offCycle, AskedBy paidBy, DateTimeOffset paidAt)
    {
        var payment = new InterestPaymentRecord
        {
            AccountId = row.AccountId,
            BusinessDate = posted.BookingDate,
            Currency = row.Currency,
            AccruedInterest = row.Amount,
            Amount = money,
            PostingId = posted.PostingId.Value,
            OffCycle = offCycle,
            PaidBy = paidBy.Name,
            PaidAt = paidAt,
        };
        context.InterestPayments.Add(payment);
        row.Amount = UnroundedAmount.Zero(row.Currency);
        return payment;
    }
}
