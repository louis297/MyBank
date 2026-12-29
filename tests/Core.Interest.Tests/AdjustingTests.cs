using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE6 R11, R12 and R14, with R25 and R26 for them: the interest adjustments of a business date. The first four tests are "A back-dated posting, by hand".</summary>
public sealed class AdjustingTests : InterestFixture
{
    /// <summary>2026-12-01, the first day on which interest is due.</summary>
    private static readonly BusinessDate Due = Day(31);

    [Test]
    public async Task A_credit_in_the_same_month()
    {
        await Start();
        var account = await AccountThatHolds(1940.71m);
        await CloseUpTo(Day(10));
        await Debit(account, 808.55m);
        await CloseUpTo(Day(20));
        await Credit(account, 1000m, valueDate: Day(15));
        await CloseAsFarAsTheAdjustments(Day(20));
        Assert.That(await AccruedOf(account), Is.EqualTo("3.09201500"));

        await AdjustAndChangeNothingElse(Day(20));

        await HasAnAdjustment(account, Day(20), "0.50000000", from: Day(15), Days(Day(15), 5, 1132.16m, 2132.16m, "0.10000000"));
        var row = (await InterestRowOf(account))!;
        Assert.That((row.Amount.ToString(), row.AccruedThrough), Is.EqualTo(("3.59201500", Day(20))));
        await WasBooked(account, Day(20), debit: Pair.Expense, credit: Pair.Payable, 0.50m);
        await EndTheClose(Day(20));
    }

    /// <summary>The interest payment that was made stays, and the next one carries the difference.</summary>
    [Test]
    public async Task A_credit_before_an_interest_payment_that_was_made_is_paid_with_the_next_one()
    {
        await Start();
        var account = await AccountThatWasCreditedLate();
        await CloseAsFarAsTheAdjustments(Day(35));
        Assert.That(await AccruedOf(account), Is.EqualTo("1.26810500"));

        await AdjustAndChangeNothingElse(Day(35));

        await HasAnAdjustment(
            account,
            Day(35),
            "2.50000000",
            from: Day(10),
            Days(Day(10), 12, 1132.16m, 2132.16m, "0.10000000"),
            Days(Day(22), 3, 2636.76m, 3636.76m, "0.10000000"),
            Days(Day(25), 6, 2330.92m, 3330.92m, "0.10000000"),
            Days(Due, 4, 2336.21m, 3336.21m, "0.10000000"));
        Assert.That(await AccruedOf(account), Is.EqualTo("3.76810500"));
        await WasBooked(account, Day(35), debit: Pair.Expense, credit: Pair.Payable, 2.50m);
        Assert.That(await PaidTo(account), Is.EqualTo(new[] { (Due, "5.29481100", 5.29m) }));

        await EndTheClose(Day(35));
        await CloseUpTo(Day(63));
        Assert.That(await PaidTo(account), Is.EqualTo(new[] { (Due, "5.29481100", 5.29m), (Day(62), "12.44225100", 12.44m) }));
    }

    [Test]
    public async Task A_debit_that_crosses_the_edge_of_a_tier()
    {
        await Start();
        var account = await AccountThatHolds(10500m, await Product(TiersOf((0m, 1.825m), (10000m, 3.65m), (50000m, 5.475m))));
        await CloseUpTo(Day(8));
        await Debit(account, 1000m, valueDate: Day(5));
        await CloseAsFarAsTheAdjustments(Day(8));
        Assert.That(await AccruedOf(account), Is.EqualTo("4.32500000"));

        await AdjustAndChangeNothingElse(Day(8));

        await HasAnAdjustment(account, Day(8), "-0.22500000", from: Day(5), Days(Day(5), 3, 10500m, 9500m, "-0.07500000"));
        Assert.That(await AccruedOf(account), Is.EqualTo("4.10000000"));
        await WasBooked(account, Day(8), debit: Pair.Payable, credit: Pair.Expense, 0.23m);
        await EndTheClose(Day(8));
    }

    [Test]
    public async Task A_reversal_that_takes_back_interest_that_was_paid()
    {
        await Start();
        var account = await AccountThatHolds(0m);
        var credit = await Credit(account, 1000m);
        await CloseUpTo(Day(33));
        await Reverse(credit);
        await CloseAsFarAsTheAdjustments(Day(33));
        Assert.That(await AccruedOf(account), Is.EqualTo("0.20090000"));

        await AdjustAndChangeNothingElse(Day(33));

        await HasAnAdjustment(account, Day(33), "-3.20000000", from: First, Days(First, 30, 1000m, 0m, "-0.10000000"), Days(Due, 2, 1003m, 3m, "-0.10000000"));
        Assert.That(await AccruedOf(account), Is.EqualTo("-2.99910000"));
        await WasBooked(account, Day(33), debit: Pair.Payable, credit: Pair.Expense, 3.20m);
        Assert.That((await Kept(account), await BalanceOf(Pair.Payable)), Is.EqualTo((3m, -3m)));
        await EndTheClose(Day(33));
    }

    [Test]
    public async Task A_past_day_that_goes_below_zero_earns_nothing()
    {
        await Start();
        var account = await AccountThatHolds(0m);
        var credit = await Credit(account, 100m);
        await CloseUpTo(Day(10));
        await Debit(account, 80m);
        await CloseUpTo(Day(15));
        await Reverse(credit);
        await CloseAsFarAsTheAdjustments(Day(15));
        Assert.That(await AccruedOf(account), Is.EqualTo("0.10000000"));

        await Adjust(Day(15));

        await HasAnAdjustment(account, Day(15), "-0.10000000", from: First, Days(First, 9, 100m, 0m, "-0.01000000"), Days(Day(10), 5, 20m, -80m, "-0.00200000"));
        Assert.That(await AccruedOf(account), Is.EqualTo("0.00000000"));
        await EndTheClose(Day(15));
    }

    [Test]
    public async Task Lines_that_change_no_balance_leave_an_adjustment_of_zero_and_no_posting()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(5));
        await Reverse(await Credit(account, 200m, valueDate: Day(3)));
        await CloseAsFarAsTheAdjustments(Day(5));

        Assert.That(await Adjust(Day(5)), Is.EqualTo(new AdjustOutcome.Adjusted(1)));

        await HasAnAdjustment(account, Day(5), "0.00000000", from: Day(3), Days(Day(3), 2, 1000m, 1000m, "0.00000000"));
        Assert.That(await AccruedOf(account), Is.EqualTo("0.50000000"));
        Assert.That(await ReferencesOfAdjustments(), Is.Empty);
        await EndTheClose(Day(5));
    }

    [Test]
    public async Task Lines_with_two_value_dates_are_one_adjustment_from_the_first_of_them()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(20));
        await Debit(account, 300m, valueDate: Day(16));
        await Credit(account, 500m, valueDate: Day(12));
        await CloseAsFarAsTheAdjustments(Day(20));

        await Adjust(Day(20));

        await HasAnAdjustment(account, Day(20), "0.28000000", from: Day(12), Days(Day(12), 4, 1000m, 1500m, "0.05000000"), Days(Day(16), 4, 1000m, 1200m, "0.02000000"));
        await EndTheClose(Day(20));
    }

    /// <summary>The balance as it was of the second is the balance as it is of the first, and the accrual and both add up to a day of 1,700.00.</summary>
    [Test]
    public async Task A_second_adjustment_of_a_day_begins_where_the_first_ended()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(20));
        await Credit(account, 500m, valueDate: Day(15));
        await CloseWithTheAdjustments(Day(20));
        await CloseUpTo(Day(25));
        await Credit(account, 200m, valueDate: Day(12));
        await CloseWithTheAdjustments(Day(25));

        await HasAnAdjustment(account, Day(20), "0.25000000", from: Day(15), Days(Day(15), 5, 1000m, 1500m, "0.05000000"));
        await HasAnAdjustment(account, Day(25), "0.26000000", from: Day(12), Days(Day(12), 3, 1000m, 1200m, "0.02000000"), Days(Day(15), 10, 1500m, 1700m, "0.02000000"));
        var accrual = (await AccrualsOf(account)).Single(row => row.BusinessDate == Day(15)).Amount;
        Assert.That((accrual + Unrounded(0.05m) + Unrounded(0.02m)).ToString(), Is.EqualTo("0.17000000"));
    }

    [Test]
    public async Task Each_day_changes_by_the_rate_set_that_held_on_it()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await ChangeRates(Snzd, Day(10), Rate(7.3m));
        await CloseUpTo(Day(12));
        await Credit(account, 1000m, valueDate: Day(8));
        await CloseAsFarAsTheAdjustments(Day(12));

        await Adjust(Day(12));

        await HasAnAdjustment(
            account, Day(12), "0.60000000", from: Day(8), Days(Day(8), 2, 1000m, 2000m, "0.10000000"), Days(Day(10), 2, 1000m, 2000m, "0.20000000", rateSet: 2));
        await EndTheClose(Day(12));
    }

    /// <summary>
    /// The first history has the credit on the 20th, dated back to the 15th; the second, in a core of its own, has it on the 15th. No interest was paid between the
    /// two dates, so the accrued interest is the same from the close of the 20th on, and so is the next interest payment.
    /// </summary>
    [Test]
    public async Task An_account_has_what_it_would_have_if_the_posting_had_been_booked_on_its_value_date()
    {
        await Start();
        var late = await AccruedAndPaid(booked: Day(20), valueDate: Day(15));
        await StartASecondCore();
        var onItsDate = await AccruedAndPaid(booked: Day(15), valueDate: null);

        Assert.That(late.Accrued, Is.EqualTo(onItsDate.Accrued));
        Assert.That(late.Paid, Is.EqualTo(onItsDate.Paid).And.Count.EqualTo(1));

        async Task<(string? Accrued, IReadOnlyList<(BusinessDate Date, string Accrued, decimal Amount)> Paid)> AccruedAndPaid(BusinessDate booked, BusinessDate? valueDate)
        {
            var account = await AccountThatHolds(1940.71m);
            await CloseUpTo(booked);
            await Credit(account, 1000m, valueDate);
            await CloseUpTo(Day(21));
            var accrued = await AccruedOf(account);
            await CloseUpTo(Due.AddDays(1));
            return (accrued, await PaidTo(account));
        }
    }

    [Test]
    public async Task A_transfer_moves_the_interest_of_both_accounts_and_nothing_in_the_GL()
    {
        await Start();
        var (from, to) = (await AccountThatHolds(1000m), await AccountThatHolds(1000m));
        await CloseUpTo(Day(5));
        await Transfer(from, to, 100m, valueDate: Day(3));
        await CloseAsFarAsTheAdjustments(Day(5));

        Assert.That(await Adjust(Day(5)), Is.EqualTo(new AdjustOutcome.Adjusted(2)));

        await HasAnAdjustment(from, Day(5), "-0.02000000", from: Day(3), Days(Day(3), 2, 1000m, 900m, "-0.01000000"));
        await HasAnAdjustment(to, Day(5), "0.02000000", from: Day(3), Days(Day(3), 2, 1000m, 1100m, "0.01000000"));
        Assert.That(await ReferencesOfAdjustments(), Is.Empty);
        await EndTheClose(Day(5));
    }

    [Test]
    public async Task A_value_date_that_is_the_opening_date_adjusts_every_day_of_the_account()
    {
        await Start();
        await CloseUpTo(Day(3));
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(7));
        await Credit(account, 1000m, valueDate: Day(3));
        await CloseAsFarAsTheAdjustments(Day(7));

        await Adjust(Day(7));

        await HasAnAdjustment(account, Day(7), "0.40000000", from: Day(3), Days(Day(3), 4, 1000m, 2000m, "0.10000000"));
        await EndTheClose(Day(7));
    }

    [Test]
    public async Task Who_gets_an_adjustment()
    {
        await Start();
        var (dormant, frozen) = (await AccountThatHolds(1000m), await AccountThatHolds(1000m));
        var (none, before, ofCl) = (await AccountThatHolds(1000m, await ProductThatPaysNone()), await AccountThatHolds(1000m, await ProductOfBefore()), await AccountOfCl());
        await CloseUpTo(Day(3));
        foreach (var account in new[] { dormant, frozen, none, before, ofCl })
        {
            await Credit(account, 1000m, valueDate: First);
        }

        await ChangeState(dormant, AccountState.Dormant);
        await Freeze(frozen);
        await CloseAsFarAsTheAdjustments(Day(3));

        Assert.That(await Adjust(Day(3)), Is.EqualTo(new AdjustOutcome.Adjusted(2)));

        foreach (var account in new[] { dormant, frozen })
        {
            await HasAnAdjustment(account, Day(3), "0.20000000", from: First, Days(First, 2, 1000m, 2000m, "0.10000000"));
        }

        foreach (var account in new[] { none, before, ofCl })
        {
            Assert.That(await AdjustmentsOf(account), Is.Empty);
            Assert.That(await InterestRowOf(account), Is.Null);
        }

        await EndTheClose(Day(3));
    }

    [Test]
    public async Task A_day_that_was_not_accrued_is_not_adjusted()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await StartTheClose(First);
        await EndTheClose(First);
        await CloseUpTo(Day(4));
        await Credit(account, 1000m, valueDate: First);
        await CloseAsFarAsTheAdjustments(Day(4));

        await Adjust(Day(4));

        await HasAnAdjustment(account, Day(4), "0.20000000", from: First, Days(Day(2), 2, 1000m, 2000m, "0.10000000"));
        await EndTheClose(Day(4));
    }

    [Test]
    public async Task A_date_with_no_back_dated_line_has_no_adjustment()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(2));
        await Credit(account, 1000m);
        await CloseAsFarAsTheAdjustments(Day(2));

        Assert.That(await Adjust(Day(2)), Is.EqualTo(new AdjustOutcome.Adjusted(0)));

        Assert.That(await AdjustmentsOf(account), Is.Empty);
        Assert.That(await AccruedOf(account), Is.EqualTo("0.30000000"));
        Assert.That(await ReferencesOfAdjustments(), Is.Empty);
    }

    /// <summary>What had accrued up to the last close is paid, off the cycle, and the credit comes after it on that day. The close of the day adjusts two days by 0.10 each.</summary>
    [Test]
    public async Task An_interest_payment_off_the_cycle_holds_no_adjustment_of_its_date()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(5));
        Assert.That(await PayOffCycle(account), Is.InstanceOf<PayOffCycleOutcome.Paid>());
        await Credit(account, 1000m, valueDate: Day(3));

        await CloseUpTo(Day(6));

        Assert.That(await PaidTo(account), Is.EqualTo(new[] { (Day(5), "0.40000000", 0.40m) }));
        await HasAnAdjustment(account, Day(5), "0.20000000", from: Day(3), Days(Day(3), 2, 1000m, 2000m, "0.10000000"));
        Assert.That(await AccruedOf(account), Is.EqualTo("0.40004000"));
    }

    [Test]
    public async Task An_interest_payment_on_the_cycle_holds_no_adjustment_of_its_date_and_the_next_one_does()
    {
        await Start(Day(28));
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Due);
        await Credit(account, 1000m, valueDate: Day(29));

        await CloseUpTo(Due.AddDays(1));

        Assert.That(await PaidTo(account), Is.EqualTo(new[] { (Due, "0.30000000", 0.30m) }));
        await HasAnAdjustment(account, Due, "0.20000000", from: Day(29), Days(Day(29), 2, 1000m, 2000m, "0.10000000"));

        await CloseUpTo(Day(63));

        Assert.That((await PaidTo(account))[^1], Is.EqualTo((Day(62), "6.40093000", 6.40m)));
    }

    [Test]
    public async Task Each_page_makes_one_posting_under_its_lowest_account_id()
    {
        var accounts = await FiveAccountsWithABackDatedCredit();

        Assert.That(await Adjust(Day(3), page: 2), Is.EqualTo(new AdjustOutcome.Adjusted(5)));

        Assert.That(
            await ReferencesOfAdjustments(), Is.EqualTo(new[] { accounts[0], accounts[2], accounts[4] }.Select(account => $"INT-ADJ-2026-11-03-{IdOf(account).Result}")));
        Assert.That(await BalanceOf(Pair.Payable), Is.EqualTo(3.00m));
    }

    [Test]
    public async Task Products_with_other_GL_accounts_of_interest_have_their_own_lines()
    {
        await Start();
        var other = await Database.OpenInterestGlAccounts(Nzd, Clock);
        var (one, two) = (await AccountThatHolds(1000m), await AccountThatHolds(1000m, await Product(Rate(3.65m), other)));
        await CloseUpTo(Day(2));
        await Credit(one, 1000m, valueDate: First);
        await Credit(two, 3000m, valueDate: First);
        await CloseAsFarAsTheAdjustments(Day(2));

        Assert.That(await Adjust(Day(2)), Is.EqualTo(new AdjustOutcome.Adjusted(2)));

        var posting = (await PostingsOf(PostingKind.Accrual)).Single(its => its.Reference.Value.StartsWith("INT-ADJ-", StringComparison.Ordinal));
        Assert.That(
            posting.Lines,
            Is.EquivalentTo(new[]
            {
                PostingLine.Of(Pair.Expense, Side.Debit, NzdOf(0.10m)), PostingLine.Of(Pair.Payable, Side.Credit, NzdOf(0.10m)),
                PostingLine.Of(other.Expense, Side.Debit, NzdOf(0.30m)), PostingLine.Of(other.Payable, Side.Credit, NzdOf(0.30m)),
            }));
        await EndTheClose(Day(2));
    }

    /// <summary>Where the work is cut off: before a page, or inside it, and there after its days, after its interest rows or after its posting.</summary>
    public enum Place
    {
        Before,
        AfterTheDays,
        AfterTheInterestRows,
        AfterThePosting,
    }

    [Test]
    public async Task Cut_off_at_any_place_it_is_done_by_the_next_run([Values(1, 2, 3)] int page, [Values] Place place)
    {
        var accounts = await FiveAccountsWithABackDatedCredit();
        var firstOfThePage = await IdOf(accounts[(page - 1) * 2]);
        var reference = $"INT-ADJ-2026-11-03-{firstOfThePage}";

        switch (place)
        {
            case Place.Before:
                Assert.That(await StoppedBefore(page), Is.EqualTo(new AdjustOutcome.Stopped()));
                break;
            case Place.AfterTheDays:
                await CutOff("AccruedInterest", $"AccountId <> {firstOfThePage} OR Amount < 0.5");
                Assert.That(() => Adjust(Day(3), page: 2), Throws.Exception);
                await CutOffNoMore("AccruedInterest");
                break;
            case Place.AfterTheInterestRows:
                await CutOff("Posting", $"PostingReference <> N'{reference}'");
                Assert.That(() => Adjust(Day(3), page: 2), Throws.Exception);
                await CutOffNoMore("Posting");
                break;
            default:
                await AsTheOwner(
                    "CREATE TRIGGER core.PostingLineOfTheTest ON core.PostingLine AFTER INSERT AS " +
                    $"IF EXISTS (SELECT 1 FROM inserted JOIN core.Posting AS posting ON posting.PostingId = inserted.PostingId WHERE posting.PostingReference = N'{reference}') THROW 50001, N'Cut off.', 1;");
                Assert.That(() => Adjust(Day(3), page: 2), Throws.Exception);
                await AsTheOwner("DROP TRIGGER core.PostingLineOfTheTest");
                break;
        }

        var committed = (page - 1) * 2;
        for (var at = 0; at < accounts.Count; at++)
        {
            Assert.That(await AdjustmentsOf(accounts[at]), Has.Count.EqualTo(at < committed ? 1 : 0), "the pages that committed, and no other");
            Assert.That(await AccruedOf(accounts[at]), Is.EqualTo(at < committed ? "0.60000000" : "0.40000000"));
        }

        Assert.That(await BalanceOf(Pair.Payable), Is.EqualTo(2.00m + (0.20m * committed)));
        Assert.That((await Compare()).Agrees, Is.True);

        Assert.That(await Adjust(Day(3), page: 2), Is.EqualTo(new AdjustOutcome.Adjusted(5)));

        await AllFiveAreAdjustedOnce(accounts);
        await EndTheClose(Day(3));
    }

    [Test]
    public async Task For_a_date_that_is_not_closing_it_writes_nothing()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(2));
        await Credit(account, 1000m, valueDate: First);

        Assert.That(await Adjust(Day(2)), Is.EqualTo(new AdjustOutcome.NotClosing(NotClosingReason.Open)));
        Assert.That(await AdjustmentsOf(account), Is.Empty);

        await CloseWithTheAdjustments(Day(2));
        Assert.That(await Adjust(Day(2)), Is.EqualTo(new AdjustOutcome.NotClosing(NotClosingReason.Closed)));
        Assert.That(await AdjustmentsOf(account), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Two_at_once_and_one_more_after_them_adjust_each_account_once()
    {
        var accounts = await FiveAccountsWithABackDatedCredit();

        var both = await Task.WhenAll(Adjust(Day(3), page: 2), Adjust(Day(3), page: 2));

        Assert.That(both, Is.All.EqualTo(new AdjustOutcome.Adjusted(5)));
        Assert.That(await Adjust(Day(3), page: 2), Is.EqualTo(new AdjustOutcome.Adjusted(5)), "a run after it has ended");
        await AllFiveAreAdjustedOnce(accounts);
        Assert.That(await ReferencesOfAdjustments(), Has.Count.EqualTo(3));
        Assert.That(Meter.Of(InterestMeter.Adjustments).Sum(its => its.Value), Is.EqualTo(5));
    }

    [Test]
    public async Task It_reads_no_clock()
    {
        Assert.That(typeof(Adjusting).GetConstructors().Single().GetParameters().Select(its => its.ParameterType), Has.None.EqualTo(typeof(TimeProvider)));
        var accounts = await FiveAccountsWithABackDatedCredit();
        Clock.Advance(TimeSpan.FromDays(365));

        Assert.That(await Adjust(Day(3)), Is.EqualTo(new AdjustOutcome.Adjusted(5)));

        await AllFiveAreAdjustedOnce(accounts);
    }

    [Test]
    public async Task An_account_that_has_no_accrual_of_the_date_is_a_fault()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await StartTheClose(First);
        await EndTheClose(First);
        await Credit(account, 1000m, valueDate: First);
        await StartTheClose(Day(2));

        Assert.That(() => Adjust(Day(2)), Throws.InvalidOperationException);

        Assert.That(await AdjustmentsOf(account), Is.Empty);
    }

    [Test]
    public async Task An_accrual_by_another_rate_set_than_the_one_that_held_is_a_fault()
    {
        await Start();
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(2));
        await Credit(account, 1000m, valueDate: First);
        await CloseAsFarAsTheAdjustments(Day(2));
        WroteWrongInterest = true;
        await AsTheOwner($"UPDATE core.Accrual SET RateSetNumber = 2 WHERE AccountId = {await IdOf(account)} AND BusinessDate = '2026-11-01'");

        Assert.That(() => Adjust(Day(2)), Throws.InvalidOperationException);

        Assert.That(await AdjustmentsOf(account), Is.Empty);
    }

    [Test]
    public async Task A_page_waits_for_no_lock_on_an_account_and_gives_up_without_the_lock_on_the_business_date()
    {
        var accounts = await FiveAccountsWithABackDatedCredit();
        await using (await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive"))
        {
            Assert.That(await Adjusting(lockTimeout: Brief).Adjust(Day(3), CancellationToken.None, CancellationToken.None), Is.EqualTo(new AdjustOutcome.TryAgainLater()));
        }

        await using (await HeldBalance.AsAPosting(Database, accounts[0]))
        {
            Assert.That(await Adjusting(lockTimeout: Brief).Adjust(Day(3), CancellationToken.None, CancellationToken.None), Is.EqualTo(new AdjustOutcome.Adjusted(5)));
        }
    }

    [Test]
    public async Task What_is_logged_and_counted_names_no_account_and_no_amount()
    {
        await FiveAccountsWithABackDatedCredit();

        await Adjust(Day(3), page: 2);

        Assert.That(AdjustingLog.At(LogLevel.Debug), Has.Count.EqualTo(3));
        Assert.That(AdjustingLog.At(LogLevel.Information).Select(entry => entry.Message), Is.EqualTo(new[] { "The interest adjustments of the business date 2026-11-03 are done: it has 5." }));
        Assert.That(AdjustingLog.Entries, Has.Count.EqualTo(4));
        Assert.That(AdjustingLog.Entries.Select(entry => entry.Message), Has.None.Contains("99-0001").And.None.Contains("0.2"));
        Assert.That(Meter.Of(InterestMeter.Adjustments).Select(its => its.Value), Is.EqualTo(new[] { 2, 2, 1 }));
    }

    /// <summary>
    /// Five accounts that hold 1,000.00 from the first day, each with a credit of 1,000.00 that is booked on the third and counts from the first, whose close has
    /// come as far as the adjustments. Each has then accrued 0.40, and its adjustment is 0.20.
    /// </summary>
    private async Task<IReadOnlyList<AccountNumber>> FiveAccountsWithABackDatedCredit()
    {
        await Start();
        var accounts = await FiveAccounts();
        await CloseUpTo(Day(3));
        foreach (var account in accounts)
        {
            await Credit(account, 1000m, valueDate: First);
        }

        await CloseAsFarAsTheAdjustments(Day(3));
        return accounts;
    }

    private async Task AllFiveAreAdjustedOnce(IReadOnlyList<AccountNumber> accounts)
    {
        foreach (var account in accounts)
        {
            await HasAnAdjustment(account, Day(3), "0.20000000", from: First, Days(First, 2, 1000m, 2000m, "0.10000000"));
            Assert.That(await AccruedOf(account), Is.EqualTo("0.60000000"));
        }

        Assert.That(await BalanceOf(Pair.Payable), Is.EqualTo(3.00m));
    }

    /// <summary>Runs it with pages of two, and signals the stop before the page with this number.</summary>
    private async Task<AdjustOutcome> StoppedBefore(int page)
    {
        using var stop = new CancellationTokenSource();
        if (page == 1)
        {
            await stop.CancelAsync();
        }

        return await Adjusting(2, new AfterPages<Adjusting>(page - 1, stop.CancelAsync)).Adjust(Day(3), stop.Token, CancellationToken.None);
    }

    /// <summary>Makes the interest adjustments of the date, which are those of one account, and holds every accrual, interest payment and posting to what it was.</summary>
    private async Task AdjustAndChangeNothingElse(BusinessDate date)
    {
        var last = (long)(await Scalar(Database.Core, "SELECT MAX(PostingId) FROM core.Posting"))!;
        var before = await Written(last);

        Assert.That(await Adjust(date), Is.EqualTo(new AdjustOutcome.Adjusted(1)));

        Assert.That(await Written(last), Is.EqualTo(before));
        Assert.That((await Compare()).Agrees, Is.True);
    }

    /// <summary>The accruals, the interest payments, and the postings up to an id with their lines, as one text.</summary>
    private async Task<string> Written(long lastPosting) => (string)(await Scalar(
        Database.Core,
        "SELECT CONCAT(CAST(N'' AS nvarchar(max)), (SELECT * FROM core.Accrual ORDER BY AccountId, BusinessDate FOR JSON PATH), " +
        "(SELECT * FROM core.InterestPayment ORDER BY InterestPaymentId FOR JSON PATH), " +
        $"(SELECT * FROM core.Posting WHERE PostingId <= {lastPosting} ORDER BY PostingId FOR JSON PATH), " +
        $"(SELECT * FROM core.PostingLine WHERE PostingId <= {lastPosting} ORDER BY PostingId, Place FOR JSON PATH))"))!;

    private async Task CloseWithTheAdjustments(BusinessDate date)
    {
        await CloseAsFarAsTheAdjustments(date);
        Assert.That(await Adjust(date), Is.InstanceOf<AdjustOutcome.Adjusted>());
        await EndTheClose(date);
    }

    /// <summary>A run of days with the same balances, each of which changes by the same.</summary>
    private static IEnumerable<(BusinessDate Day, decimal Before, decimal After, int RateSet, string Amount)> Days(
        BusinessDate first, int count, decimal before, decimal after, string amount, int rateSet = 1) =>
        Enumerable.Range(0, count).Select(at => (first.AddDays(at), before, after, rateSet, amount));

    private async Task HasAnAdjustment(
        AccountNumber account, BusinessDate date, string amount, BusinessDate from, params IEnumerable<(BusinessDate Day, decimal Before, decimal After, int RateSet, string Amount)>[] days)
    {
        var adjustment = (await AdjustmentsOf(account)).Single(row => row.BusinessDate == date);
        Assert.That((adjustment.Amount.ToString(), adjustment.FirstValueDate), Is.EqualTo((amount, from)));
        Assert.That(await AdjustedDaysOf(account, date), Is.EqualTo(days.SelectMany(its => its)));
    }

    private async Task WasBooked(AccountNumber account, BusinessDate date, GlAccountNumber debit, GlAccountNumber credit, decimal amount)
    {
        var posting = (await PostingsOf(PostingKind.Accrual))[^1];
        Assert.That(
            (posting.Reference, posting.BookingDate, posting.ValueDate, posting.AskedBy, posting.Narrative),
            Is.EqualTo((InterestReferences.OfAPageOfAdjustments(date, await IdOf(account)), date, date, "eod", (Narrative?)null)));
        Assert.That(posting.Lines, Is.EqualTo(new[] { PostingLine.Of(debit, Side.Debit, NzdOf(amount)), PostingLine.Of(credit, Side.Credit, NzdOf(amount)) }));
    }

    private async Task<IReadOnlyList<string>> ReferencesOfAdjustments() =>
        [.. (await PostingsOf(PostingKind.Accrual)).Select(posting => posting.Reference.Value).Where(reference => reference.StartsWith("INT-ADJ-", StringComparison.Ordinal))];
}
