using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R22 and R23, with R31 and R32 for them: the interest payments of a business date.</summary>
public sealed class PayingTests : InterestFixture
{
    /// <summary>2026-11-30, the last day of a month: most of these tests begin on it.</summary>
    private static readonly BusinessDate Eve = Day(30);

    /// <summary>2026-12-01, the first day on which interest is due.</summary>
    private static readonly BusinessDate Due = Day(31);

    /// <summary>The month of the table, and the first interest payment after it.</summary>
    [Test]
    public async Task The_close_of_the_first_of_a_month_pays_what_the_month_before_accrued()
    {
        await Start();
        var account = await AccountThatHolds(1940.71m);
        await CloseUpTo(Day(10));
        await Debit(account, 808.55m);
        await CloseUpTo(Day(22));
        await Credit(account, 1504.60m);
        await CloseUpTo(Day(25));
        await Debit(account, 305.84m);
        await CloseUpTo(Due);
        Assert.That(await PaymentsOf(account), Is.Empty, "after the closes of November");

        await CloseUpTo(Due.AddDays(1));

        var payment = (await PaymentsOf(account)).Single();
        Assert.That(
            (payment.BusinessDate, payment.AccruedInterest, payment.Amount, payment.OffCycle, payment.PaidBy, payment.PaidAt),
            Is.EqualTo((Due, Unrounded(5.294811m), NzdOf(5.29m), false, "eod", Clock.GetUtcNow())));
        var posting = (await PostingsOf(PostingKind.Interest)).Single();
        var id = await IdOf(account);
        Assert.That(
            (posting.Id.Value, posting.Reference.Value, posting.BookingDate, posting.ValueDate, posting.AskedBy, posting.Narrative),
            Is.EqualTo((payment.PostingId, $"INT-PAY-2026-12-01-{id}", Due, Due, "eod", (Narrative?)null)));
        Assert.That(
            posting.Lines, Is.EqualTo(new[] { PostingLine.Of(Pair.Payable, Side.Debit, NzdOf(5.29m)), PostingLine.Of(Deposits, Side.Credit, NzdOf(5.29m), id, LineNumber.Of(5)) }));
        Assert.That(await Kept(account), Is.EqualTo(2336.21m));

        // Interest earns interest: the accrual of the date is by the balance with its interest in it.
        Assert.That((await AccrualsOf(account))[^1].Balance, Is.EqualTo(NzdOf(2336.21m)));
        Assert.That(await AccruedOf(account), Is.EqualTo("0.23362100"));
        Assert.That((await BalanceOf(Pair.Payable), await BalanceOf(Pair.Expense)), Is.EqualTo((0.23m, 5.52m)));
    }

    [Test]
    public async Task On_a_date_on_which_no_interest_is_due_nothing_is_paid_and_nothing_is_read()
    {
        await Start(Eve);
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Due);

        Assert.That(await Pay(Day(29)), Is.EqualTo(new PayOutcome.Paid(0)), "a date that is not closing");

        Assert.That(await PaymentsOf(account), Is.Empty);
        Assert.That(PayingLog.At(LogLevel.Debug), Is.Empty);
    }

    /// <summary>The small balances of the spec, worked out by hand there.</summary>
    [Test]
    public async Task What_is_paid_is_rounded_half_away_from_zero_and_what_rounds_to_zero_goes_on()
    {
        await Start();
        var (five, half) = (await AccountThatHolds(5m), await AccountThatHolds(0.50m));

        await CloseUpTo(BusinessDate.Of(2026, 12, 2));
        Assert.That(await PaidTo(five), Is.EqualTo(new[] { (Due, "0.01500000", 0.02m) }));
        Assert.That(await PaidTo(half), Is.Empty);
        Assert.That(await AccruedOf(half), Is.EqualTo("0.00155000"));

        await CloseUpTo(BusinessDate.Of(2027, 3, 1));
        Assert.That(await PaidTo(half), Is.Empty, "on 2027-01-01 and on 2027-02-01");
        await CloseUpTo(BusinessDate.Of(2027, 3, 2));
        Assert.That(await PaidTo(half), Is.EqualTo(new[] { (BusinessDate.Of(2027, 3, 1), "0.00600000", 0.01m) }));
    }

    [Test]
    public async Task Who_is_paid()
    {
        await Start(Day(29));
        var (dormant, frozen, closed, none) =
            (await AccountThatHolds(1000m), await AccountThatHolds(1000m), await AccountThatHolds(40m), await AccountThatHolds(1000m, await ProductThatPaysNone()));
        await ChangeState(dormant, AccountState.Dormant);
        await Freeze(frozen);
        await CloseUpTo(Eve);
        await Debit(closed, 40m);
        await ChangeState(closed, AccountState.Closed);

        await CloseUpTo(Due.AddDays(1));

        foreach (var account in new[] { dormant, frozen })
        {
            Assert.That(await PaidTo(account), Is.EqualTo(new[] { (Due, "0.20000000", 0.20m) }));
            Assert.That(await Kept(account), Is.EqualTo(1000.20m));
        }

        foreach (var account in new[] { closed, none })
        {
            Assert.That(await PaymentsOf(account), Is.Empty);
        }

        Assert.That(await AccruedOf(closed), Is.EqualTo("0.00400000"));
        Assert.That(await AccrualsOf(closed), Has.Count.EqualTo(1));
    }

    /// <summary>
    /// The accounts of every currency stand in one order, so a page has those of two. By hand: a day of 100,000.00 is 10.00 in NZD and 5.00 in USD, and one of
    /// 1,000.00 is 0.10 and 0.05. The customer gave no tax number, so 45 of each hundred is withheld: 4.50, 2.25, 0.045 and 0.0225.
    /// </summary>
    [Test]
    public async Task A_page_with_accounts_in_two_currencies_pays_and_taxes_each_in_its_own()
    {
        var usd = Currency.FromCode("USD");
        await Start(Eve, usd);
        var (cash, pair, taxPayable) = (
            await Database.OpenGlAccount(GlAccountType.Asset, usd, clock: Clock), await Database.OpenInterestGlAccounts(usd, Clock), await Database.OpenTaxPayable(usd, Clock));
        var susd = await Database.OpenProduct(
            usd, dayCount: DayCountWord.Of("actual365"), tiers: Tiers.Of(Tier.Of(Money.Zero(usd), AnnualRate.Of(1.825m))), clock: Clock, interestGlAccounts: pair, taxPayable: taxPayable);
        var customer = await CustomerWithNoTaxData();
        var accounts = new[] { await AccountOf(customer, 100_000m), await DollarsOf(100_000m), await AccountOf(customer, 1000m), await DollarsOf(1000m) };
        await CloseUpTo(Due);
        await StartTheClose(Due);

        Assert.That(await Pay(Due), Is.EqualTo(new PayOutcome.Paid(4)));

        var paid = new List<(Money, Money, decimal)>();
        foreach (var account in accounts)
        {
            paid.Add(((await PaymentsOf(account)).Single().Amount, (await WithholdingsOf(account)).Single().Amount, await Kept(account)));
        }

        Assert.That(paid, Is.EqualTo(new[]
        {
            (NzdOf(10m), NzdOf(4.50m), 100_005.50m), (Dollars(5m), Dollars(2.25m), 100_002.75m), (NzdOf(0.10m), NzdOf(0.05m), 1000.05m), (Dollars(0.05m), Dollars(0.02m), 1000.03m),
        }));
        Assert.That((await BalanceOf(Pair.Payable), await BalanceOf(pair.Payable)), Is.EqualTo((0m, 0m)), "all that had accrued is paid, in both");
        Assert.That((await BalanceOf(TaxPayable), await BalanceOf(taxPayable)), Is.EqualTo((4.55m, 2.27m)));

        Money Dollars(decimal amount) => Money.Of(amount, usd);

        async Task<AccountNumber> DollarsOf(decimal amount)
        {
            var account = await Database.OpenAccount(susd, customer, Clock);
            await Credit(account, Dollars(amount), cash);
            return account;
        }
    }

    [Test]
    public async Task Accrued_interest_below_zero_is_not_paid()
    {
        await Start(Eve);
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Due);
        WroteWrongInterest = true;
        await AsTheOwner($"UPDATE core.AccruedInterest SET Amount = -0.02 WHERE AccountId = {await IdOf(account)}");
        await PostToTheGl(Pair.Payable, Cash, 0.12m);
        await StartTheClose(Due);

        Assert.That(await Pay(Due), Is.EqualTo(new PayOutcome.Paid(0)));

        Assert.That(await PaymentsOf(account), Is.Empty);
        Assert.That(await PostingsOf(PostingKind.Interest), Is.Empty);
        Assert.That(await AccruedOf(account), Is.EqualTo("-0.02000000"));
    }

    /// <summary>Where the work is cut off: before a page, or inside it, and there after its postings or after its interest payments.</summary>
    public enum Place
    {
        Before,
        AfterThePostings,
        AfterThePayments,
    }

    [Test]
    public async Task Cut_off_at_any_place_it_is_done_by_the_next_run([Values(1, 2, 3)] int page, [Values] Place place)
    {
        await Start(Eve);
        var (accounts, small) = (await FiveAccounts(), await AccountThatHolds(5m));
        await CloseUpTo(Due);
        await StartTheClose(Due);
        var first = (await IdOf(accounts[(page - 1) * 2])).Value;

        switch (place)
        {
            case Place.Before:
                Assert.That(await StoppedBefore(page), Is.EqualTo(new PayOutcome.Stopped()));
                break;
            case Place.AfterThePostings:
                await CutOff("InterestPayment", $"AccountId <> {first}");
                Assert.That(() => Pay(Due, page: 2), Throws.Exception);
                await CutOffNoMore("InterestPayment");
                break;
            default:
                await CutOff("AccruedInterest", $"AccountId <> {first} OR Amount <> 0");
                Assert.That(() => Pay(Due, page: 2), Throws.Exception);
                await CutOffNoMore("AccruedInterest");
                break;
        }

        Assert.That(await Balances(accounts), Is.EqualTo(accounts.Select((_, at) => at < (page - 1) * 2 ? 1000.10m : 1000m)), "the pages that committed, and no other");

        Assert.That(await Pay(Due, page: 2), Is.EqualTo(new PayOutcome.Paid(5)));

        foreach (var account in accounts)
        {
            Assert.That(await PaidTo(account), Is.EqualTo(new[] { (Due, "0.10000000", 0.10m) }));
            Assert.That((await Kept(account), await AccruedOf(account)), Is.EqualTo((1000.10m, "0.00000000")));
        }

        Assert.That(await PaymentsOf(small), Is.Empty, "it had nothing to pay, and has nothing still");
        Assert.That(await PostingsOf(PostingKind.Interest), Has.Count.EqualTo(5));
        Assert.That(await BalanceOf(Pair.Payable), Is.Zero);
    }

    /// <summary>Each held 1,000.00 for three days, and has accrued 0.30. What the postings of the due date take back of it is known when the date has closed.</summary>
    [Test]
    public async Task An_account_whose_balance_of_a_past_day_a_posting_of_the_date_lowered_is_passed_over()
    {
        await Start(Day(28));
        var (reversed, debited, lowerForADay) = (await AccountThatHolds(0m), await AccountThatHolds(1000m), await AccountThatHolds(1000m));
        var credit = await Credit(reversed, 1000m);
        await CloseUpTo(Due);
        await Reverse(credit);
        await Debit(debited, 600m, valueDate: Day(29));
        await Debit(lowerForADay, 100m, valueDate: Day(29));
        await Credit(lowerForADay, 100m, valueDate: Eve);

        await CloseUpTo(Due.AddDays(1));

        foreach (var account in new[] { reversed, debited, lowerForADay })
        {
            Assert.That(await PaymentsOf(account), Is.Empty);
            Assert.That(await WithheldFrom(account), Is.Empty);
        }

        Assert.That(await PostingsOf(PostingKind.Interest), Is.Empty);
        Assert.That(
            (await AccruedOf(reversed), await AccruedOf(debited), await AccruedOf(lowerForADay)),
            Is.EqualTo(("0.00000000", "0.22000000", "0.39000000")), "what is left of it, and the accrual of the date");
        Assert.That(await PayOffCycle(debited), Is.InstanceOf<PayOffCycleOutcome.Paid>());
        Assert.That(await PaidTo(debited), Is.EqualTo(new[] { (Due.AddDays(1), "0.22000000", 0.22m) }));
        Assert.That((await Compare()).Agrees, Is.True);
    }

    [Test]
    public async Task An_account_whose_past_balances_the_postings_of_the_date_did_not_lower_is_paid()
    {
        await Start(Day(28));
        var (late, reversedAtOnce, debitedLater) = (await AccountThatHolds(1000m), await AccountThatHolds(1000m), await AccountThatHolds(1000m));
        await CloseUpTo(Due);
        await Credit(late, 1000m, valueDate: Day(29));
        await Reverse(await Credit(reversedAtOnce, 500m, valueDate: Day(29)));
        await Credit(debitedLater, 500m, valueDate: Day(29));
        await Debit(debitedLater, 500m, valueDate: Eve);

        await CloseUpTo(Due.AddDays(1));

        foreach (var account in new[] { late, reversedAtOnce, debitedLater })
        {
            Assert.That(await PaidTo(account), Is.EqualTo(new[] { (Due, "0.30000000", 0.30m) }));
        }
    }

    [Test]
    public async Task Stopped_and_run_again_it_passes_over_the_same_accounts([Values(2, 3)] int page)
    {
        await Start(Eve);
        var accounts = await FiveAccounts();
        await CloseUpTo(Due);
        await Debit(accounts[1], 400m, valueDate: Eve);
        await Debit(accounts[2], 400m, valueDate: Eve);
        await StartTheClose(Due);
        Assert.That(await StoppedBefore(page), Is.EqualTo(new PayOutcome.Stopped()));

        Assert.That(await Pay(Due, page: 2), Is.EqualTo(new PayOutcome.Paid(3)));

        Assert.That(await Balances(accounts), Is.EqualTo(new[] { 1000.10m, 600m, 600m, 1000.10m, 1000.10m }));
        Assert.That(await PostingsOf(PostingKind.Interest), Has.Count.EqualTo(3));
    }

    [Test]
    public async Task For_a_date_that_is_not_closing_it_writes_nothing()
    {
        await Start(Eve);
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Due);

        Assert.That(await Pay(Due), Is.EqualTo(new PayOutcome.NotClosing(NotClosingReason.Open)));
        Assert.That(await PaymentsOf(account), Is.Empty);

        await CloseUpTo(Due.AddDays(1));
        Assert.That(await Pay(Due), Is.EqualTo(new PayOutcome.NotClosing(NotClosingReason.Closed)));
        Assert.That(await PaymentsOf(account), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_run_that_was_overtaken_by_the_accruals_of_the_date_pays_nothing_late()
    {
        await Start(Eve);
        var before = await AccountThatHolds(1000m);
        await CloseUpTo(Due);
        var late = await AccountThatHolds(1000m);
        await StartTheClose(Due);
        await Pay(Due);
        await Accrue(Due);
        Assert.That((await AccruedOf(before), await AccruedOf(late)), Is.EqualTo(("0.10001000", "0.10000000")));

        Assert.That(await Pay(Due), Is.EqualTo(new PayOutcome.Paid(1)));

        Assert.That(await PaymentsOf(before), Has.Count.EqualTo(1));
        Assert.That(await PaymentsOf(late), Is.Empty);
        Assert.That((await AccruedOf(before), await AccruedOf(late)), Is.EqualTo(("0.10001000", "0.10000000")));
    }

    /// <summary>The account has accrued nothing on the last day of the month. By then it has 0.10 of the date and 0.10 of the interest adjustment, and neither is due.</summary>
    [Test]
    public async Task A_run_that_was_overtaken_by_the_interest_adjustments_of_the_date_pays_nothing_late()
    {
        await Start(Eve);
        var account = await AccountThatHolds(0m);
        await CloseUpTo(Due);
        await Credit(account, 1000m, valueDate: Eve);
        await CloseAsFarAsTheAdjustments(Due);
        await Adjust(Due);
        Assert.That(await AccruedOf(account), Is.EqualTo("0.20000000"));

        Assert.That(await Pay(Due), Is.EqualTo(new PayOutcome.Paid(0)));

        Assert.That(await PaymentsOf(account), Is.Empty);
        Assert.That(await AccruedOf(account), Is.EqualTo("0.20000000"));
    }

    [Test]
    public async Task Two_at_once_pay_each_account_once()
    {
        await Start(Eve);
        var accounts = await FiveAccounts();
        await CloseUpTo(Due);
        await StartTheClose(Due);

        var both = await Task.WhenAll(Pay(Due, page: 2), Pay(Due, page: 2));

        Assert.That(both, Is.All.EqualTo(new PayOutcome.Paid(5)));
        Assert.That(await Balances(accounts), Is.All.EqualTo(1000.10m));
        foreach (var account in accounts)
        {
            Assert.That(await PaymentsOf(account), Has.Count.EqualTo(1));
        }

        Assert.That(Meter.Of(InterestMeter.Payments).Sum(its => its.Value), Is.EqualTo(5));
    }

    [Test]
    public async Task A_page_waits_for_the_lock_on_an_account_that_it_pays_and_for_the_lock_on_the_business_date()
    {
        await Start(Eve);
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Due);
        await StartTheClose(Due);
        await using (await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive"))
        {
            Assert.That(await Paying(lockTimeout: Brief).Pay(Due, CancellationToken.None, CancellationToken.None), Is.EqualTo(new PayOutcome.TryAgainLater()));
        }

        await using (await HeldBalance.AsAPosting(Database, account))
        {
            Assert.That(await Paying(lockTimeout: Brief).Pay(Due, CancellationToken.None, CancellationToken.None), Is.EqualTo(new PayOutcome.TryAgainLater()));
        }

        Assert.That(await PaymentsOf(account), Is.Empty);
        Assert.That(await Pay(Due), Is.EqualTo(new PayOutcome.Paid(1)));
    }

    [Test]
    public async Task What_is_logged_and_counted_names_no_account_and_no_amount()
    {
        await Start(Eve);
        await FiveAccounts();
        await CloseUpTo(Due);
        await StartTheClose(Due);

        await Pay(Due, page: 2);

        Assert.That(PayingLog.At(LogLevel.Debug), Has.Count.EqualTo(3));
        Assert.That(PayingLog.At(LogLevel.Information).Select(entry => entry.Message), Is.EqualTo(new[] { "The interest that was due on the business date 2026-12-01 is paid: it has 5 interest payments." }));
        Assert.That(PayingLog.Entries, Has.Count.EqualTo(4));
        Assert.That(PayingLog.Entries.Select(entry => entry.Message), Has.None.Contains("99-0001").And.None.Contains("0.1"));
        Assert.That(Meter.Of(InterestMeter.Payments).Sum(its => its.Value), Is.EqualTo(5));
        Assert.That(Meter.Of(InterestMeter.Payments).Select(its => its.Occasion), Is.All.EqualTo("cycle"));
    }

    /// <summary>Runs it with pages of two, and signals the stop before the page with this number.</summary>
    private async Task<PayOutcome> StoppedBefore(int page)
    {
        using var stop = new CancellationTokenSource();
        if (page == 1)
        {
            await stop.CancelAsync();
        }

        return await Paying(2, new AfterPages<Paying>(page - 1, stop.CancelAsync)).Pay(Due, stop.Token, CancellationToken.None);
    }

    private async Task<IReadOnlyList<decimal>> Balances(IEnumerable<AccountNumber> accounts)
    {
        var balances = new List<decimal>();
        foreach (var account in accounts)
        {
            balances.Add(await Kept(account));
        }

        return balances;
    }
}
