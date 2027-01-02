using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.States;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.TakingOn;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Interest.Tests;

/// <summary>MG3 R21 to R25 and R31: taking on accounts with what they had earned, as a load asks for it.</summary>
public sealed class TakingOnAccountsTests : InterestFixture
{
    private static readonly BusinessDate TheDate = BusinessDate.Of(2026, 12, 6);
    private static readonly BusinessDate AsAt = BusinessDate.Of(2026, 12, 5);
    private static readonly CustomerNumber TheCustomer = CustomerNumber.Of("C000005");
    private static readonly AccountNumber TheNumber = AccountNumber.Of("99-0001-0000037-000");
    private static readonly GlAccountNumber Transit = TakingOnFixtures.MigrationTransit(Nzd);
    private static readonly TakeAccountOnAnswer Already = new TakeAccountOnAnswer.AlreadyTakenOn();
    private static readonly TakeAccountOnAnswer Used = Refused(new AccountTakingOnRefusal.AccountNumberUsed());

    private ListLogger<TakingOnAccounts> Log { get; } = new();

    [Test]
    public void An_account_brings_no_interest_below_zero() =>
        Assert.That(() => new AccountWithInterest(Account(ProductCode.Of("SNZD")), Unrounded(-0.00000001m)), Throws.InstanceOf<ArgumentOutOfRangeException>());

    [Test]
    public async Task An_account_is_taken_on_with_its_opening_accrued_interest_as_its_interest_row()
    {
        await Ready();

        Assert.That(await TakeOn(Brought(13.16m)), Is.EqualTo(new[] { new TakeAccountOnAnswer.TakenOn(TheNumber) }));

        Assert.That(await RecordOf(TheNumber), Is.EqualTo(("13.16000000", AsAt)));
        var row = await InterestRowOf(TheNumber);
        Assert.That((row?.Amount.ToString(), row?.AccruedThrough), Is.EqualTo(("13.16000000", AsAt)));
        Assert.That(await Kept(TheNumber), Is.EqualTo(1000m));
        var posting = (await PostingsOf(PostingKind.Accrual)).Single();
        Assert.That(
            (posting.Reference.Value, posting.BookingDate, posting.ValueDate, posting.AskedBy, posting.Narrative),
            Is.EqualTo(($"OPN-000001-I-{await IdOf(TheNumber)}", TheDate, TheDate, "load", (Narrative?)null)));
        Assert.That(posting.Lines, Is.EqualTo(new[] { PostingLine.Of(Pair.Expense, Side.Debit, NzdOf(13.16m)), PostingLine.Of(Pair.Payable, Side.Credit, NzdOf(13.16m)) }));
        Assert.That(Logged(), Is.EqualTo(new[]
        {
            (LogLevel.Information, "Took accounts on for the batch 1, as at 2026-12-05, which load asked for: 1 taken on, 0 taken on already, 0 refused."),
        }));
    }

    [Test]
    public async Task An_account_that_had_earned_nothing_has_a_record_of_zero_and_one_under_a_product_that_pays_none_has_no_record()
    {
        await Ready();
        var none = Brought(0m, Number(1), await ProductThatPaysNone());

        Assert.That(await TakeOn(Brought(0m), none), Has.Length.EqualTo(2).And.All.InstanceOf<TakeAccountOnAnswer.TakenOn>());

        Assert.That((await RecordOf(TheNumber), await AccruedOf(TheNumber)), Is.EqualTo((("0.00000000", AsAt), "0.00000000")));
        Assert.That((await RecordOf(Number(1)), await AccruedOf(Number(1))), Is.EqualTo((((string, BusinessDate)?)null, (string?)null)));
        Assert.That(await PostingsOf(PostingKind.Accrual), Is.Empty);
    }

    [Test]
    public async Task Interest_that_the_core_has_no_place_for_is_refused_and_the_others_of_the_page_are_taken_on()
    {
        await Ready(Currency.FromCode("USD"));
        var (paysNone, ofBefore) = (await ProductThatPaysNone(), await ProductOfBefore());
        var inUsd = new AccountWithInterest(Account(Snzd, Number(3)), UnroundedAmount.FromCalculation(1m, Currency.FromCode("USD")));

        var answers = await TakeOn(
            Brought(0.01m, Number(1), paysNone), Brought(0.01m, Number(2), ofBefore), inUsd, Brought(0m, Number(4), ofBefore), Brought(1m, Number(5), ProductCode.Of("NONE")), Brought(13.16m));

        var paysNoneRefusal = new TakeAccountOnAnswer.Refused(new TakeAccountOnRefusal.InterestUnderAProductThatPaysNone());
        Assert.That(answers, Is.EqualTo(new TakeAccountOnAnswer[]
        {
            paysNoneRefusal, paysNoneRefusal, Refused(new AccountTakingOnRefusal.WrongCurrency(Nzd)), new TakeAccountOnAnswer.TakenOn(Number(4)),
            Refused(new AccountTakingOnRefusal.UnknownProduct()), new TakeAccountOnAnswer.TakenOn(TheNumber),
        }));
        Assert.That(await Accounts(), Is.EqualTo(2));
        Assert.That(await RecordOf(Number(4)), Is.Null, "its product names no GL accounts of interest");
        Assert.That(Logged(), Is.EqualTo(new[]
        {
            (LogLevel.Information, "Took accounts on for the batch 1, as at 2026-12-05, which load asked for: 2 taken on, 0 taken on already, 4 refused."),
            (LogLevel.Information, $"Refused to take on the account {Number(1)}: interestUnderAProductThatPaysNone."),
            (LogLevel.Information, $"Refused to take on the account {Number(2)}: interestUnderAProductThatPaysNone."),
            (LogLevel.Information, $"Refused to take on the account {Number(3)}: wrongCurrency."),
            (LogLevel.Information, $"Refused to take on the account {Number(5)}: unknownProduct."),
        }));
    }

    [Test]
    public async Task The_interest_of_a_page_is_booked_by_one_posting_each_account_rounded_by_itself()
    {
        await Ready();
        var another = await Product(Rate(1m));

        var answers = await TakeOn(Brought(0m, Number(1), another), Brought(13.16m), Brought(0.004m, Number(2)), Brought(0.005m, Number(3), another));

        Assert.That(answers, Has.Length.EqualTo(4).And.All.InstanceOf<TakeAccountOnAnswer.TakenOn>());
        var posting = (await PostingsOf(PostingKind.Accrual)).Single();
        Assert.That(posting.Reference.Value, Is.EqualTo($"OPN-000001-I-{await IdOf(Number(1))}"), "the lowest account id");
        Assert.That(posting.Lines, Is.EqualTo(new[] { PostingLine.Of(Pair.Expense, Side.Debit, NzdOf(13.17m)), PostingLine.Of(Pair.Payable, Side.Credit, NzdOf(13.17m)) }));
    }

    [Test]
    public async Task The_interest_of_an_account_that_is_refused_is_not_booked_with_that_of_its_page()
    {
        await Ready();
        var ofNobody = new AccountWithInterest(Account(Snzd, Number(1)) with { Customer = CustomerNumber.Of("C000009") }, Unrounded(5m));

        Assert.That(
            await TakeOn(Brought(13.16m), ofNobody, Brought(7m, Number(2))),
            Is.EqualTo(new[] { new TakeAccountOnAnswer.TakenOn(TheNumber), Refused(new AccountTakingOnRefusal.UnknownCustomer()), new TakeAccountOnAnswer.TakenOn(Number(2)) }));

        Assert.That((await PostingsOf(PostingKind.Accrual)).Single().Lines.Select(line => line.Amount), Is.EqualTo(new[] { NzdOf(20.16m), NzdOf(20.16m) }));
    }

    [Test]
    public async Task A_page_whose_interest_all_rounds_to_zero_has_no_posting_of_it()
    {
        await Ready();

        Assert.That(await TakeOn(Brought(0.004m), Brought(0.0049m, Number(1))), Has.All.InstanceOf<TakeAccountOnAnswer.TakenOn>());

        Assert.That(await PostingsOf(PostingKind.Accrual), Is.Empty);
        Assert.That(await AccruedOf(Number(1)), Is.EqualTo("0.00490000"));
    }

    [Test]
    public async Task A_page_of_two_currencies_books_the_interest_of_each()
    {
        var usd = Currency.FromCode("USD");
        await Ready(usd);
        var inUsd = await Database.OpenProduct(usd, dayCount: DayCountWord.Of("actual365"), tiers: Tiers.Of(Tier.Of(Money.Zero(usd), AnnualRate.Of(1m))), clock: Clock);
        var dollars = new AccountWithInterest(Account(inUsd, Number(1)) with { Balance = Money.Of(5m, usd) }, UnroundedAmount.FromCalculation(0.5m, usd));

        Assert.That(await TakeOn(Brought(13.16m), dollars), Has.All.InstanceOf<TakeAccountOnAnswer.TakenOn>());

        Assert.That(
            (await PostingsOf(PostingKind.Accrual)).Single().Lines.Select(line => line.Amount).Order(Comparer<Money>.Create((one, other) => one.Amount.CompareTo(other.Amount))),
            Is.EqualTo(new[] { Money.Of(0.5m, usd), Money.Of(0.5m, usd), NzdOf(13.16m), NzdOf(13.16m) }));
    }

    [Test]
    public async Task What_does_not_hold_as_at_the_day_before_the_business_date_is_refused_as_a_page()
    {
        await Ready();

        foreach (var asAt in new[] { BusinessDate.Of(2026, 12, 4), TheDate })
        {
            Assert.That(await Outcome([Brought(13.16m)], asAt: asAt), Is.EqualTo(new TakeAccountsOnOutcome.NotTheDayBefore(TheDate)));
        }

        Assert.That(await Accounts(), Is.Zero);
        Assert.That(Logged(), Is.EqualTo(new[]
        {
            (LogLevel.Information, "Refused to take accounts on for the batch 1, as at 2026-12-04, which load asked for: notTheDayBefore."),
            (LogLevel.Information, "Refused to take accounts on for the batch 1, as at 2026-12-06, which load asked for: notTheDayBefore."),
        }));
    }

    [Test]
    public async Task While_the_core_is_not_taking_business_it_is_to_be_tried_again_later()
    {
        await Ready();
        await StartTheClose(TheDate);

        Assert.That(await Outcome([Brought(13.16m)]), Is.EqualTo(new TakeAccountsOnOutcome.TryAgainLater()));

        Assert.That(await Accounts(), Is.Zero);
        Assert.That(Log.Entries, Is.Empty);
    }

    /// <summary>
    /// The use case takes the date once itself, Core.Accounts once more, and the engine for each of its three postings: of the two balances, and of the interest.
    /// Whenever it comes to its end among them, nothing of the page stays, and the page is asked for again.
    /// </summary>
    [Test]
    public async Task A_date_that_comes_to_its_end_within_a_page_is_to_be_tried_again_later_and_nothing_of_the_page_stays([Range(0, 4)] int reads)
    {
        Mode = CalendarMode.RealCalendar;
        await Ready();
        AccountWithInterest[] page = [Brought(13.16m), Brought(0.10m, Number(1))];
        var before = await PostingsOf(PostingKind.Opening);

        TakeAccountsOnOutcome? outcome = null;

        await Assert.DoesNotThrowAsync(async () => outcome = await Outcome(page, taking: new BusinessDateTaking(Calendar, new MidnightClock(Calendar, TheDate, reads))));

        Assert.That(outcome, Is.EqualTo(new TakeAccountsOnOutcome.TryAgainLater()));
        Assert.That((await Accounts(), (await PostingsOf(PostingKind.Opening)).Count, (await PostingsOf(PostingKind.Accrual)).Count), Is.EqualTo((0, before.Count, 0)));
        Assert.That(Log.Entries, Is.Empty);
        Assert.That(
            await Outcome(page, taking: new BusinessDateTaking(Calendar, new MidnightClock(Calendar, TheDate, 5))),
            Is.InstanceOf<TakeAccountsOnOutcome.Answered>(), "five times are enough for the page");
        Assert.That(await Accounts(), Is.EqualTo(2));
    }

    /// <summary>A repeat is answered from its accounts only while the day as at is the one before the business date (R24). After a close, no account of the page is looked at.</summary>
    [Test]
    public async Task The_same_page_again_after_a_date_has_closed_is_not_as_at_the_day_before_for_all_of_it()
    {
        await Ready();
        AccountWithInterest[] page = [Brought(13.16m), Brought(0m, Number(1))];
        await TakeOn(page);
        await Database.MoveTheBusinessDateOn(1, Clock);

        Assert.That(await Outcome(page), Is.EqualTo(new TakeAccountsOnOutcome.NotTheDayBefore(TheDate.AddDays(1))));

        Assert.That(await Accounts(), Is.EqualTo(2));
        Assert.That(await PostingsOf(PostingKind.Opening), Has.Count.EqualTo(2), "one for each balance");
    }

    [Test]
    public async Task The_same_page_again_is_taken_on_already_and_books_nothing()
    {
        await Ready();
        AccountWithInterest[] page = [Brought(13.16m), Brought(0m, Number(1)), Brought(0m, Number(2), await ProductThatPaysNone())];
        await TakeOn(page);

        Assert.That(await TakeOn(page), Is.EqualTo(new[] { Already, Already, Already }));
        Assert.That(await TakeOn([Brought(13.16m), Brought(7m, Number(3))]), Is.EqualTo(new[] { Already, new TakeAccountOnAnswer.TakenOn(Number(3)) }));

        Assert.That(await Accounts(), Is.EqualTo(4));
        Assert.That((await PostingsOf(PostingKind.Accrual)).Select(posting => posting.Lines[0].Amount), Is.EqualTo(new[] { NzdOf(13.16m), NzdOf(7m) }));
    }

    [Test]
    public async Task An_account_number_that_an_account_has_with_another_interest_is_refused_with_a_warning()
    {
        await Ready();
        await TakeOn(Brought(13.16m));

        Assert.That(await TakeOn(Brought(13.16000001m)), Is.EqualTo(new[] { Used }));
        Assert.That(await TakeOn(Brought(0m)), Is.EqualTo(new[] { Used }));
        Assert.That(await TakeOn(new AccountWithInterest(Account(Snzd) with { Balance = NzdOf(1m) }, Unrounded(13.16m))), Is.EqualTo(new[] { Used }));

        Assert.That(Logged()[^1], Is.EqualTo((LogLevel.Warning, $"Refused to take on the account {TheNumber}: accountNumberUsed.")));
        Assert.That(await RecordOf(TheNumber), Is.EqualTo(("13.16000000", AsAt)));
    }

    [Test]
    public async Task One_account_number_twice_in_a_page_is_answered_from_the_first()
    {
        await Ready();

        Assert.That(
            await TakeOn(Brought(13.16m), Brought(13.16m), Brought(13.17m)), Is.EqualTo(new[] { new TakeAccountOnAnswer.TakenOn(TheNumber), Already, Used }));
        Assert.That((await PostingsOf(PostingKind.Accrual)).Single().Lines[0].Amount, Is.EqualTo(NzdOf(13.16m)));
    }

    [Test]
    public async Task An_account_whose_balance_has_moved_and_that_was_paid_since_is_still_the_one_that_was_taken_on()
    {
        await Ready();
        var account = new AccountWithInterest(Account(Snzd) with { Holds = [new HoldToTakeOn(NzdOf(5m), StatedReason.Of("Card payment"))] }, Unrounded(13.16m));
        await TakeOn(account);
        await Debit(TheNumber, 10m);
        Assert.That(await PayOffCycle(TheNumber), Is.InstanceOf<PayOffCycleOutcome.Paid>());

        Assert.That(await TakeOn(account), Is.EqualTo(new[] { Already }));
    }

    [Test]
    public async Task A_page_that_cannot_be_is_a_mistake_of_the_caller()
    {
        await Ready();
        var hold = new HoldToTakeOn(NzdOf(0.01m), StatedReason.Of("Card payment"));
        var many = new AccountWithInterest(Account(Snzd) with { Holds = [.. Enumerable.Repeat(hold, 5_001)] }, Unrounded(0m));

        Assert.That(() => Outcome([]), Throws.ArgumentException);
        Assert.That(() => Outcome([.. Enumerable.Repeat(Brought(0m), 501)]), Throws.ArgumentException);
        Assert.That(() => Outcome([many]), Throws.ArgumentException);
        Assert.That(() => Outcome([Brought(0m)], transit: [new(Nzd, Transit), new(Nzd, Cash)]), Throws.ArgumentException);
        Assert.That(await Accounts(), Is.Zero);
    }

    [Test]
    public async Task Of_two_at_once_that_bring_one_page_each_account_is_taken_on_once()
    {
        await Ready();
        using var meeting = new MeetingClock(Clock);
        AccountWithInterest[] page = [Brought(13.16m), Brought(7m, Number(1))];

        var answers = await MeetingClock.Both(() => TakeOn(page, meeting), () => TakeOn(page, meeting));

        Assert.That(
            answers,
            Is.EquivalentTo(new TakeAccountOnAnswer[][] { [new TakeAccountOnAnswer.TakenOn(TheNumber), new TakeAccountOnAnswer.TakenOn(Number(1))], [Already, Already] }));
        Assert.That(await Accounts(), Is.EqualTo(2));
        Assert.That((await PostingsOf(PostingKind.Accrual)).Single().Lines[0].Amount, Is.EqualTo(NzdOf(20.16m)));
    }

    [Test]
    public async Task The_first_close_accrues_on_top_of_what_the_account_brought()
    {
        await Ready();
        await TakeOn(Brought(13.16m));

        await CloseUpTo(TheDate.AddDays(1));

        Assert.That((await AccrualsOf(TheNumber)).Select(row => (row.BusinessDate, row.Amount.ToString())), Is.EqualTo(new[] { (TheDate, "0.10000000") }));
        var row = await InterestRowOf(TheNumber);
        Assert.That((row?.Amount.ToString(), row?.AccruedThrough), Is.EqualTo(("13.26000000", TheDate)));
        Assert.That(await RecordOf(TheNumber), Is.EqualTo(("13.16000000", AsAt)), "the record stays");
    }

    [Test]
    public async Task The_first_interest_payment_pays_what_the_account_brought_and_withholds_the_tax_on_it()
    {
        await Ready();
        await TakeOn(Brought(13.16m));
        Assert.That(await SetTaxData(TheCustomer, TheDate, Given("49091850")), Is.InstanceOf<Tax.SetTaxDataOutcome.Set>());

        Assert.That(await PayOffCycle(TheNumber), Is.InstanceOf<PayOffCycleOutcome.Paid>());

        Assert.That(await PaidTo(TheNumber), Is.EqualTo(new[] { (TheDate, "13.16000000", 13.16m) }));
        Assert.That((await WithheldFrom(TheNumber)).Single().Tax, Is.EqualTo(4.34m));
        Assert.That((await Kept(TheNumber), await AccruedOf(TheNumber)), Is.EqualTo((1008.82m, "0.00000000")));

        await CloseUpTo(TheDate.AddDays(1));
        Assert.That(await AccruedOf(TheNumber), Is.EqualTo("0.10088200"), "the record counts no more");
    }

    [Test]
    public async Task An_account_is_not_closed_while_what_it_brought_would_be_paid()
    {
        await Ready();
        var empty = new AccountWithInterest(Account(Snzd, Number(1)) with { Balance = NzdOf(0m) }, Unrounded(0.004m));
        await TakeOn(new AccountWithInterest(Account(Snzd) with { Balance = NzdOf(0m) }, Unrounded(13.16m)), empty);

        Assert.That(await AskFor(AccountState.Closed, TheNumber), Is.InstanceOf<StateChangeOutcome.AccruedInterest>());
        Assert.That(await AskFor(AccountState.Closed, Number(1)), Is.InstanceOf<StateChangeOutcome.Answered>());
        Assert.That(await StateOf(Number(1)), Is.EqualTo(AccountState.Closed));
    }

    [Test]
    public async Task The_fixture_takes_an_account_on_and_opens_the_migration_transit_account_itself()
    {
        await Start(TheDate);
        await Database.TakeOnCustomer(TheCustomer.Value, clock: Clock);

        Assert.That(async () => await Database.TakeOnAccount(Account(Snzd), 13.16m, Clock), Is.EqualTo(TheNumber));

        Assert.That((await BalanceOf(Transit), await AccruedOf(TheNumber)), Is.EqualTo((1000m, "13.16000000")));
    }

    /// <summary>A core on 2026-12-06 with the migration transit account of each currency, and the customer.</summary>
    private async Task Ready(params Currency[] more)
    {
        await Start(TheDate, more);
        foreach (var currency in (Currency[])[Nzd, .. more])
        {
            await Database.OpenMigrationTransit(currency, Clock);
        }

        await Database.TakeOnCustomer(TheCustomer.Value, clock: Clock);
    }

    private static AccountNumber Number(int place) => TakingOnFixtures.NumberKeptElsewhere(100 + place);

    private static AccountToTakeOn Account(ProductCode product, AccountNumber? number = null) => new()
    {
        Number = number ?? TheNumber,
        Customer = TheCustomer,
        Product = product,
        FirstOpenedOn = BusinessDate.Of(2025, 3, 22),
        UnusedSince = BusinessDate.Of(2026, 11, 20),
        Balance = NzdOf(1000m),
    };

    /// <summary>An account that brings 1,000.00 and this interest, under SNZD unless another product is given.</summary>
    private AccountWithInterest Brought(decimal interest, AccountNumber? number = null, ProductCode? product = null) =>
        new(Account(product ?? Snzd, number), Unrounded(interest));

    private static TakeAccountOnAnswer Refused(AccountTakingOnRefusal reason) => new TakeAccountOnAnswer.Refused(new TakeAccountOnRefusal.OfTheAccount(reason));

    private Task<TakeAccountsOnOutcome> Outcome(
        AccountWithInterest[] page, BusinessDate? asAt = null, IReadOnlyList<MigrationTransitAccount>? transit = null, TimeProvider? time = null, BusinessDateTaking? taking = null)
    {
        taking ??= Taking;
        var engine = new PostingEngine(taking, Clock);
        var (ledger, products) = (LedgerStore.Contexts(Database.Core), new ProductReading(ProductsStore.Contexts(Database.Core)));
        var accounts = new AccountsTakingOn(taking, engine, Postings, new ChartReading(ledger), products, NewZealandAccountNumberRule.OfTheNewCore, time ?? Clock);
        return new TakingOnAccounts(Transactions(), taking, products, accounts, engine, Log).TakeOn(
            BatchNumber.Of(1),
            asAt ?? AsAt,
            transit ?? [new(Nzd, Transit), new(Currency.FromCode("USD"), TakingOnFixtures.MigrationTransit(Currency.FromCode("USD")))],
            page,
            AskedBy.Of("load"),
            CancellationToken.None);
    }

    private Task<TakeAccountOnAnswer[]> TakeOn(params AccountWithInterest[] page) => TakeOn(page, null);

    private async Task<TakeAccountOnAnswer[]> TakeOn(AccountWithInterest[] page, TimeProvider? time) =>
        await Outcome(page, time: time) is TakeAccountsOnOutcome.Answered answered ? [.. answered.Answers] : [];

    /// <summary>The opening accrued interest of an account, or null when it has none.</summary>
    private async Task<(string Amount, BusinessDate AsAt)?> RecordOf(AccountNumber number)
    {
        var id = (await IdOf(number)).Value;
        await using var context = InterestStore.Contexts(Database.Core).Create();
        return await context.OpeningAccruedInterest.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == id) is { } record ? (record.Amount.ToString(), record.AsAt) : null;
    }

    private async Task<int> Accounts()
    {
        await using var context = AccountsStore.Contexts(Database.Core).Create();
        return await context.Accounts.CountAsync();
    }

    private (LogLevel Level, string Message)[] Logged() => [.. Log.Entries.Select(entry => (entry.Level, entry.Message))];
}
