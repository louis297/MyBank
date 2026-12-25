using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R16, R17, R18, R20 and R22, and PE6 R13 and R19, for their domain code: when interest is due, the posting references, the money of accrued interest, the lines of a page, and who earns.</summary>
public sealed class InterestRulesTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly InterestGlAccounts Pair = Of("5010-NZD", "2020-NZD");

    [TestCase("2026-12-01", true)]
    [TestCase("2027-01-01", true)]
    [TestCase("2028-03-01", true)]
    [TestCase("2026-11-30", false)]
    [TestCase("2026-12-02", false)]
    [TestCase("2028-02-29", false)]
    [TestCase("2026-12-31", false)]
    public void Interest_is_due_on_the_first_day_of_a_month(string date, bool isDue) => Assert.That(InterestDue.On(Date(date)), Is.EqualTo(isDue));

    [Test]
    public void The_references_of_interest()
    {
        Assert.That(InterestReferences.OfAPayment(Date("2026-12-01"), AccountId.Of(45)), Is.EqualTo(PostingReference.Of("INT-PAY-2026-12-01-45")));
        Assert.That(InterestReferences.OfAPage(Date("2026-12-01"), AccountId.Of(45)), Is.EqualTo(PostingReference.Of("INT-ACC-2026-12-01-45")));
    }

    [Test]
    public void The_references_of_what_a_back_dated_posting_brings_and_of_a_write_off()
    {
        Assert.That(InterestReferences.OfAPageOfAdjustments(Date("2026-12-05"), AccountId.Of(45)), Is.EqualTo(PostingReference.Of("INT-ADJ-2026-12-05-45")));
        Assert.That(InterestReferences.OfAWriteOff(Date("2026-12-04"), AccountId.Of(45)), Is.EqualTo(PostingReference.Of("INT-WOF-2026-12-04-45")));

        var tooLong = AccountId.Of(10_000_000_000_000_000);
        Assert.That(() => InterestReferences.OfAPageOfAdjustments(Date("2026-12-05"), tooLong), Throws.ArgumentException);
        Assert.That(() => InterestReferences.OfAWriteOff(Date("2026-12-04"), tooLong), Throws.ArgumentException);
    }

    [Test]
    public void An_account_id_of_16_digits_fills_a_reference_and_a_longer_one_makes_none()
    {
        var (longest, tooLong) = (AccountId.Of(9_999_999_999_999_999), AccountId.Of(10_000_000_000_000_000));

        Assert.That(InterestReferences.OfAPayment(Date("2026-12-01"), longest).Value, Has.Length.EqualTo(35));
        Assert.That(InterestReferences.OfAPage(Date("2026-12-01"), longest).Value, Has.Length.EqualTo(35));
        Assert.That(() => InterestReferences.OfAPayment(Date("2026-12-01"), tooLong), Throws.ArgumentException);
        Assert.That(() => InterestReferences.OfAPage(Date("2026-12-01"), tooLong), Throws.ArgumentException);
    }

    [TestCase("0.77628400", "0.97035500", "0.19")]
    [TestCase("0.00450000", "0.00500000", "0.01")]
    [TestCase("0.00100000", "0.00150000", "0.00")]
    [TestCase("0.00400000", "-0.00600000", "-0.01")]
    public void The_GL_holds_what_the_accrued_interest_rounds_to(string before, string after, string booked) =>
        Assert.That(AccruedMoney.OfAnAccrual(Unrounded(before), Unrounded(after)).ToString(), Is.EqualTo(Read(booked).ToString()));

    [TestCase("5.29481100", "5.29")]
    [TestCase("0.01500000", "0.02")]
    [TestCase("0.00500000", "0.01")]
    [TestCase("0.00499999", null)]
    [TestCase("0.00000000", null)]
    [TestCase("-0.02000000", null)]
    public void What_is_paid_is_the_accrued_interest_rounded_when_that_is_above_zero(string accrued, string? paid) =>
        Assert.That(AccruedMoney.ToPay(Unrounded(accrued)), paid is null ? Is.Null : Is.EqualTo(Read(paid!)));

    [TestCase("-2.99910000", "3.00")]
    [TestCase("-0.00500000", "0.01")]
    [TestCase("-0.00499999", null)]
    [TestCase("0.00000000", null)]
    [TestCase("0.02000000", null)]
    public void What_is_written_off_is_the_accrued_interest_rounded_and_without_its_sign_when_that_is_below_zero(string accrued, string? writtenOff) =>
        Assert.That(AccruedMoney.ToWriteOff(Unrounded(accrued)), writtenOff is null ? Is.Null : Is.EqualTo(Read(writtenOff!)));

    [TestCase(null, true)]
    [TestCase("0.00000000", true)]
    [TestCase("0.00499999", true)]
    [TestCase("0.00500000", false)]
    [TestCase("1.74663900", false)]
    [TestCase("-0.00499999", true)]
    [TestCase("-0.00500000", false)]
    public void An_account_may_be_closed_when_its_accrued_interest_rounds_to_zero(string? accrued, bool may) =>
        Assert.That(AccruedMoney.AllowsClosing(accrued is null ? null : Unrounded(accrued)), Is.EqualTo(may));

    /// <summary>Each account is rounded by itself: the sum of the three before rounding is 0.01.</summary>
    [Test]
    public void An_interest_payable_is_compared_with_the_rounded_accrued_interest_of_each_of_its_accounts()
    {
        UnroundedAmount[] accrued = [Unrounded("0.00500000"), Unrounded("0.00500000"), Unrounded("0.00400000")];

        var agrees = GlAccountInterest.Of(Pair.Payable, Read("0.02"), accrued);
        var differs = GlAccountInterest.Of(Pair.Payable, Read("0.01"), accrued);
        var none = GlAccountInterest.Of(Pair.Payable, Read("0.00"), []);

        Assert.That((agrees.AccruedInterest, agrees.Difference, agrees.Agrees), Is.EqualTo((Read("0.02"), Read("0.00"), true)));
        Assert.That((differs.AccruedInterest, differs.Difference, differs.Agrees), Is.EqualTo((Read("0.02"), Read("-0.01"), false)));
        Assert.That((none.AccruedInterest, none.Agrees), Is.EqualTo((Read("0.00"), true)));
    }

    [Test]
    public void The_accruals_of_one_pair_are_booked_as_one_debit_and_one_credit()
    {
        var lines = PageLines.Of([new(Pair, Read("0.19")), new(Pair, Read("0.00")), new(Pair, Read("0.01"))]);

        Assert.That(lines, Is.EqualTo(new[] { Line("5010-NZD", Side.Debit, "0.20"), Line("2020-NZD", Side.Credit, "0.20") }));
    }

    [Test]
    public void Each_pair_has_its_own_lines_in_the_order_of_the_GL_account_numbers()
    {
        var lines = PageLines.Of(
        [
            new(Of("5020-NZD", "2020-NZD"), Read("0.03")),
            new(Of("5010-NZD", "2021-NZD"), Read("0.02")),
            new(Pair, Read("0.01")),
            new(Of("5020-NZD", "2020-NZD"), Read("0.04")),
        ]);

        Assert.That(lines, Is.EqualTo(new[]
        {
            Line("5010-NZD", Side.Debit, "0.01"), Line("2020-NZD", Side.Credit, "0.01"),
            Line("5010-NZD", Side.Debit, "0.02"), Line("2021-NZD", Side.Credit, "0.02"),
            Line("5020-NZD", Side.Debit, "0.07"), Line("2020-NZD", Side.Credit, "0.07"),
        }));
    }

    [Test]
    public void A_total_below_zero_has_the_sides_exchanged_and_one_of_zero_has_no_line()
    {
        Assert.That(
            PageLines.Of([new(Pair, Read("0.01")), new(Pair, Read("-0.04"))]),
            Is.EqualTo(new[] { Line("2020-NZD", Side.Debit, "0.03"), Line("5010-NZD", Side.Credit, "0.03") }));
        Assert.That(PageLines.Of([new(Pair, Read("0.00"))]), Is.Empty);
        Assert.That(PageLines.Of([new(Pair, Read("0.01")), new(Pair, Read("-0.01"))]), Is.Empty);
        Assert.That(PageLines.Of([]), Is.Empty);
    }

    [Test]
    public void An_account_earns_interest_when_its_product_names_where_it_is_booked_and_it_is_not_closed()
    {
        Assert.That(EarningInterest.Is(Pair, AccountState.Open), Is.True);
        Assert.That(EarningInterest.Is(Pair, AccountState.Dormant), Is.True);
        Assert.That(EarningInterest.Is(Pair, AccountState.Closed), Is.False);
        Assert.That(EarningInterest.Is(null, AccountState.Open), Is.False);
    }

    private static BusinessDate Date(string text) => BusinessDate.FromDateOnly(DateOnly.ParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

    private static InterestGlAccounts Of(string expense, string payable) => new(GlAccountNumber.Of(expense), GlAccountNumber.Of(payable));

    private static PostingLine Line(string glAccount, Side side, string amount) => PostingLine.Of(GlAccountNumber.Of(glAccount), side, Read(amount));

    private static UnroundedAmount Unrounded(string text) => UnroundedAmount.FromCalculation(decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture), Nzd);

    private static Money Read(string text) => Money.Of(decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture), Nzd);
}
