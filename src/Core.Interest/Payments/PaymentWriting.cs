using MyBank.Core.Accounts.Postings;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Payments;

/// <summary>How any interest payment is written, once its bank postings were asked for in the same transaction (PE2 R22, PE4 R15).</summary>
internal static class PaymentWriting
{
    /// <summary>
    /// Those of the interest payments that are posted now. Left out are those that were posted before, by another run that has paid the account since its interest
    /// row was read here. Throws for any other answer, and when the interest was answered in one way and its tax in another.
    /// </summary>
    /// <param name="asked">The interest payments, in the order in which their bank postings were asked for.</param>
    /// <param name="answers">The answers to all of those bank postings, in their order.</param>
    public static IReadOnlyList<BookedPayment> Booked(IEnumerable<PaymentToMake> asked, IReadOnlyList<BankPostingAnswer> answers)
    {
        var booked = new List<BookedPayment>();
        var at = 0;
        foreach (var payment in asked)
        {
            var interest = answers[at++];
            var tax = payment.HasATaxToPost ? answers[at++] : null;
            switch (interest, tax)
            {
                case (BankPostingAnswer.Posted posted, null or BankPostingAnswer.Posted):
                    booked.Add(new BookedPayment(payment, posted, tax as BankPostingAnswer.Posted));
                    break;
                case (BankPostingAnswer.AlreadyPosted, null or BankPostingAnswer.AlreadyPosted):
                    break;
                default:
                    throw new InvalidOperationException($"An interest payment of the account id {payment.Row.AccountId} could not be booked. Its interest: {interest}. Its tax: {tax}.");
            }
        }

        return booked;
    }

    /// <summary>
    /// Writes the interest payments with their withholdings, and takes the accrued interest of each interest row to zero. What the rounding left is dropped.
    /// </summary>
    /// <param name="context">The context of the transaction in which they were posted.</param>
    /// <param name="booked">The interest payments.</param>
    /// <param name="offCycle">Whether an operator asked for them.</param>
    /// <param name="paidBy">Who asked.</param>
    /// <param name="paidAt">The system time.</param>
    /// <param name="cancellationToken">Ends the work.</param>
    public static async Task<IReadOnlyList<InterestPaymentRecord>> Write(
        this InterestDbContext context, IReadOnlyList<BookedPayment> booked, bool offCycle, AskedBy paidBy, DateTimeOffset paidAt, CancellationToken cancellationToken)
    {
        var payments = booked.Select(its => PaymentOf(its, offCycle, paidBy, paidAt)).ToList();
        context.InterestPayments.AddRange(payments);
        foreach (var (row, _, _, _) in booked.Select(its => its.Payment))
        {
            row.Amount = UnroundedAmount.Zero(row.Currency);
        }

        // The database gives an interest payment its id, which is the key of its withholding.
        await context.SaveChangesAsync(cancellationToken);
        context.Withholdings.AddRange(booked.Zip(payments).Where(its => its.First.Payment.Tax is not null).Select(its => WithholdingOf(its.First, its.Second)));
        await context.SaveChangesAsync(cancellationToken);
        return payments;
    }

    private static InterestPaymentRecord PaymentOf(BookedPayment booked, bool offCycle, AskedBy paidBy, DateTimeOffset paidAt) => new()
    {
        AccountId = booked.Payment.Row.AccountId,
        BusinessDate = booked.Interest.BookingDate,
        Currency = booked.Payment.Row.Currency,
        AccruedInterest = booked.Payment.Row.Amount,
        Amount = booked.Payment.Money,
        PostingId = booked.Interest.PostingId.Value,
        OffCycle = offCycle,
        PaidBy = paidBy.Name,
        PaidAt = paidAt,
    };

    private static WithholdingRecord WithholdingOf(BookedPayment booked, InterestPaymentRecord payment)
    {
        var tax = booked.Payment.Tax!;
        return new WithholdingRecord
        {
            InterestPaymentId = payment.InterestPaymentId,
            AccountId = payment.AccountId,
            Currency = payment.Currency,
            CustomerNumber = tax.Customer.Value,
            TaxDataNumber = tax.TaxData?.Value,
            Treatment = tax.Withheld.Treatment,
            Rate = tax.Withheld.Rate?.Value,
            Amount = tax.Withheld.Tax,
            PostingId = booked.Tax?.PostingId.Value,
        };
    }
}
