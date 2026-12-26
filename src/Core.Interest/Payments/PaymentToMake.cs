using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Payments;

/// <summary>An interest payment that is about to be made, on the cycle or off it (PE2 R22, PE4 R15).</summary>
/// <param name="Row">The interest row of the account, as it stood when the money was worked out.</param>
/// <param name="Money">What it pays: the accrued interest, rounded.</param>
/// <param name="InterestPayable">The interest payable of the product of the account.</param>
/// <param name="Tax">What is to be withheld from it, or null when the product of the account names no tax payable.</param>
internal sealed record PaymentToMake(AccruedInterestRecord Row, Money Money, GlAccountNumber InterestPayable, TaxToWithhold? Tax)
{
    /// <summary>Whether there is a tax to post. One of zero is recorded, and not posted.</summary>
    public bool HasATaxToPost => Tax is { Withheld.Tax: var tax } && tax > Money.Zero(tax.Currency);

    /// <summary>
    /// Its bank postings on a business date: a credit of the account against the interest payable, and right after it, when there is a tax to post, a debit of the
    /// account against the tax payable.
    /// </summary>
    public IEnumerable<BankPosting> PostingsOn(BusinessDate date)
    {
        var account = AccountId.Of(Row.AccountId);
        yield return BankPosting.Of(InterestReferences.OfAPayment(date, account), PostingKind.Interest, account, Side.Credit, Money, InterestPayable);
        if (HasATaxToPost)
        {
            yield return BankPosting.Of(InterestReferences.OfATax(date, account), PostingKind.Tax, account, Side.Debit, Tax!.Withheld.Tax, Tax.TaxPayable);
        }
    }
}

/// <summary>An interest payment whose bank postings are posted.</summary>
/// <param name="Payment">The interest payment.</param>
/// <param name="Interest">The posting of its interest.</param>
/// <param name="Tax">The posting of its tax, or null when it has none.</param>
internal sealed record BookedPayment(PaymentToMake Payment, BankPostingAnswer.Posted Interest, BankPostingAnswer.Posted? Tax);
