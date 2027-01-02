using Microsoft.Data.SqlClient;
using MyBank.Backends.NewCore.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Primitives;
using AccountNumber = MyBank.Core.Accounts.Domain.AccountNumber;
using PortAccountNumber = MyBank.Backends.Port.Domain.AccountNumber;
using RefusalReason = MyBank.Backends.Port.Domain.RefusalReason;

namespace MyBank.Backends.NewCore.Tests;

/// <summary>MG1 R22 to R26: a booking of the port in the new core, and every row of the table "The answer of a booking".</summary>
public sealed class BookingTests : AdapterFixture
{
    private static readonly BookingAnswer Booked = new BookingAnswer.Booked();

    /// <summary>An account number for a test that reads no store.</summary>
    private static readonly AccountNumber AnAccount = AccountNumber.Of("99-0001-0500007-000");

    private static BookingReference NewBooking() => BookingReference.Of($"MB-{Guid.NewGuid():N}");

    private static BookingAnswer Refused(RefusalReason reason) => new BookingAnswer.Refused(reason);

    private static BookingRequest Request(Direction direction, AccountNumber account, Money amount, BookingReference? reference = null) =>
        BookingRequest.Of(OnThePort(account), direction, amount, reference ?? NewBooking());

    private Task<BookingAnswer> Book(Direction direction, AccountNumber account, Money amount, BookingReference? reference = null) =>
        Backend.Book(Request(direction, account, amount, reference), CancellationToken.None);

    /// <summary>Opens a GL account of the test's own as the settlement account of a currency.</summary>
    private async Task<GlAccountNumber> Settlement(Currency? currency = null)
    {
        var account = await Cash(currency);
        SettlementAccounts[(currency ?? Nzd).Code] = account.Value;
        return account;
    }

    private async Task<Posting?> PostingOf(BookingReference reference) => await Postings.Read(PostingReference.Of(reference.Text), CancellationToken.None);

    /// <summary>Holds that the booking is refused for the reason, that it left no posting, and that nobody is told.</summary>
    private async Task AssertRefused(RefusalReason reason, Direction direction, AccountNumber account, Money amount)
    {
        var reference = NewBooking();
        Assert.That(await Book(direction, account, amount, reference), Is.EqualTo(Refused(reason)));
        Assert.That(await PostingOf(reference), Is.Null);
        Assert.That(ErrorLines, Is.Empty);
    }

    /// <summary>
    /// Holds that the answer is "try again later" and says each of these, that a person is told the same with the booking and its account, and that neither text
    /// has the amount, which every test that calls this makes 12.34. The answer has no account number (R25).
    /// </summary>
    private void AssertForAPerson(BookingAnswer answer, BookingRequest booking, params string[] says)
    {
        Assert.That(answer, Is.InstanceOf<BookingAnswer.TryAgainLater>());
        var reason = ((BookingAnswer.TryAgainLater)answer).Reason;
        Assert.That(ErrorLines.TryDequeue(out var line), Is.True, "a person is told");
        Assert.That(ErrorLines, Is.Empty, "a person is told once");
        foreach (var text in says)
        {
            Assert.That(reason, Does.Contain(text));
            Assert.That(line, Does.Contain(text));
        }

        Assert.That(line, Does.Contain(booking.Reference.Text).And.Contains(booking.Account.Text).And.Not.Contain("12.34"));
        Assert.That(reason, Does.Not.Contain(booking.Account.Text).And.Not.Contain("12.34"));
    }

    [Test]
    public async Task A_credit_and_a_debit_are_one_posting_each_against_the_settlement_account()
    {
        await OnTheSharedDatabase();
        var (settlement, account, credit, debit) = (await Settlement(), await NewAccount(), NewBooking(), NewBooking());

        Assert.That(await Book(Direction.Credit, account, NzdOf(100m), credit), Is.EqualTo(Booked));
        Assert.That(await Book(Direction.Debit, account, NzdOf(30m), debit), Is.EqualTo(Booked));

        foreach (var (reference, onTheAccount, amount) in new[] { (credit, Side.Credit, 100m), (debit, Side.Debit, 30m) })
        {
            var posting = (await PostingOf(reference))!;
            Assert.That(
                (posting.Kind, posting.BookingDate, posting.ValueDate, posting.Narrative, posting.AskedBy, posting.Reverses),
                Is.EqualTo((PostingKind.Movement, Today, Today, (Narrative?)null, "backend-port", (PostingId?)null)));
            Assert.That(posting.Lines, Has.Count.EqualTo(2));
            Assert.That(posting.Lines.Single(line => line.Account is not null), Has.Property("Side").EqualTo(onTheAccount).And.Property("Amount").EqualTo(NzdOf(amount)));
            Assert.That(posting.Lines.Single(line => line.Account is null).GlAccount, Is.EqualTo(settlement));
        }

        Assert.That((await ItemsOf(account)).Cast<Movement>().Select(item => item.BookingReference), Is.EqualTo(new[] { credit, debit }), "the activity gives the booking reference back");
        Assert.That(ErrorLines, Is.Empty);
    }

    [Test]
    public async Task The_settlement_account_holds_the_credits_less_the_debits_and_nothing_else_is_posted()
    {
        await InFastForward();
        var (settlement, account) = (await Settlement(), await NewAccount());

        await Book(Direction.Credit, account, NzdOf(100m));
        await Book(Direction.Debit, account, NzdOf(30m));

        Assert.That(await BalanceOf(settlement), Is.EqualTo(NzdOf(70m)));
        await using var connection = new SqlConnection(Database.Core);
        await connection.OpenAsync();
        await using var count = new SqlCommand("SELECT COUNT(*) FROM core.Posting", connection);
        Assert.That(await count.ExecuteScalarAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task An_account_that_the_bank_does_not_have_is_unknown()
    {
        await OnTheSharedDatabase();
        await Settlement();

        await AssertRefused(RefusalReason.UnknownAccount, Direction.Credit, Nobodys(), NzdOf(1m));
        await AssertRefused(RefusalReason.UnknownAccount, Direction.Debit, Nobodys(), NzdOf(1m));
    }

    [Test]
    public async Task A_text_that_is_no_account_number_of_the_bank_is_an_unknown_account_and_the_core_is_not_asked()
    {
        await OnTheSharedDatabase();
        var booking = BookingRequest.Of(PortAccountNumber.Of("99-0009-0000001-000"), Direction.Credit, NzdOf(1m), NewBooking());

        Assert.That(await WithNoStore.Book(booking, CancellationToken.None), Is.EqualTo(Refused(RefusalReason.UnknownAccount)));
    }

    [Test]
    public async Task An_amount_in_another_currency_than_the_accounts_differs()
    {
        await OnTheSharedDatabase();
        await Settlement(Usd);

        await AssertRefused(RefusalReason.CurrencyDiffers, Direction.Credit, await NewAccount(), Money.Of(1m, Usd));
    }

    [Test]
    public async Task A_closed_account_takes_neither_a_credit_nor_a_debit()
    {
        await OnTheSharedDatabase();
        await Settlement();
        var account = await NewAccount();
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(account, AccountState.Closed));

        await AssertRefused(RefusalReason.AccountClosed, Direction.Credit, account, NzdOf(1m));
        await AssertRefused(RefusalReason.AccountClosed, Direction.Debit, account, NzdOf(1m));
    }

    [Test]
    public async Task An_account_that_is_frozen_for_debits_is_blocked_for_a_debit_and_takes_a_credit()
    {
        await OnTheSharedDatabase();
        await Settlement();
        var account = await AccountWith(NzdOf(100m));
        await Placed(PlaceFreeze(account));

        await AssertRefused(RefusalReason.AccountBlocked, Direction.Debit, account, NzdOf(1m));
        Assert.That(await Book(Direction.Credit, account, NzdOf(1m)), Is.EqualTo(Booked));
    }

    [Test]
    public async Task An_account_that_is_frozen_for_all_activity_is_blocked_for_both()
    {
        await OnTheSharedDatabase();
        await Settlement();
        var account = await AccountWith(NzdOf(100m));
        await Placed(PlaceFreeze(account, FreezeBlocks.AllActivity));

        await AssertRefused(RefusalReason.AccountBlocked, Direction.Debit, account, NzdOf(1m));
        await AssertRefused(RefusalReason.AccountBlocked, Direction.Credit, account, NzdOf(1m));
    }

    [Test]
    public async Task A_dormant_account_is_blocked_for_a_debit_and_takes_a_credit()
    {
        await OnTheSharedDatabase();
        await Settlement();
        var account = await AccountWith(NzdOf(100m));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));

        await AssertRefused(RefusalReason.AccountBlocked, Direction.Debit, account, NzdOf(1m));
        Assert.That(await Book(Direction.Credit, account, NzdOf(1m)), Is.EqualTo(Booked));
    }

    [Test]
    public async Task A_debit_that_the_available_balance_does_not_cover_is_refused_and_is_booked_once_it_does()
    {
        await OnTheSharedDatabase();
        await Settlement();
        var (account, debit) = (await AccountWith(NzdOf(100m)), NewBooking());
        await AssertRefused(RefusalReason.InsufficientFunds, Direction.Debit, account, NzdOf(100.01m));
        var hold = await Placed(PlaceHold(account, NzdOf(40m)));

        Assert.That(await Book(Direction.Debit, account, NzdOf(60.01m), debit), Is.EqualTo(Refused(RefusalReason.InsufficientFunds)));
        await Released(ReleaseHold(hold));

        Assert.That(await Book(Direction.Debit, account, NzdOf(60.01m), debit), Is.EqualTo(Booked), "a refusal is not remembered");
    }

    [Test]
    public async Task A_booking_that_is_asked_for_again_is_booked_once_whatever_has_become_of_the_account()
    {
        await InFastForward();
        await Settlement();
        var (account, credit, debit) = (await NewAccount(), NewBooking(), NewBooking());
        await Book(Direction.Credit, account, NzdOf(100m), credit);
        await Book(Direction.Debit, account, NzdOf(100m), debit);

        Assert.That(await Book(Direction.Debit, account, NzdOf(100m), debit), Is.EqualTo(Booked), "the money that it took is gone");
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(account, AccountState.Closed));
        await OnDay(2);
        await StartAloneOn(Day(2));

        Assert.That(await Book(Direction.Credit, account, NzdOf(100m), credit), Is.EqualTo(Booked), "the account is closed, and the core takes no business");
        Assert.That(await ItemsOf(account), Has.Count.EqualTo(2));
        Assert.That(ErrorLines, Is.Empty);
    }

    /// <summary>Starts the close of this business date, and does not finish it.</summary>
    private async Task StartAloneOn(BusinessDate date) =>
        Assert.That(await Closing().Start(date, CancellationToken.None), Is.InstanceOf<Core.Ledger.BusinessDates.StartCloseOutcome.Started>());

    [Test]
    public async Task Two_calls_at_once_for_one_booking_make_one_posting_and_both_are_booked()
    {
        await OnTheSharedDatabase();
        await Settlement();
        var (account, reference) = (await NewAccount(), NewBooking());

        Task<BookingAnswer>[] both;
        await using (var held = await HeldBalance.AsAPosting(Database, account))
        {
            both = [Book(Direction.Credit, account, NzdOf(5m), reference), Book(Direction.Credit, account, NzdOf(5m), reference)];
            await held.UntilWaiting(2, both);
        }

        Assert.That(await Task.WhenAll(both), Is.EqualTo(new[] { Booked, Booked }));
        Assert.That(await ItemsOf(account), Has.Count.EqualTo(1));
        Assert.That(ErrorLines, Is.Empty);
    }

    [Test]
    public async Task A_booking_reference_that_the_core_holds_for_another_booking_is_never_answered_booked()
    {
        await OnTheSharedDatabase();
        await Settlement();
        var (account, another, reference) = (await AccountWith(NzdOf(500m)), await AccountWith(NzdOf(500m)), NewBooking());
        await Book(Direction.Credit, account, NzdOf(5m), reference);
        var before = (await ItemsOf(account), await ItemsOf(another));

        foreach (var booking in new[]
        {
            Request(Direction.Credit, account, NzdOf(12.34m), reference),
            Request(Direction.Debit, account, NzdOf(12.34m), reference),
            Request(Direction.Credit, another, NzdOf(12.34m), reference),
        })
        {
            AssertForAPerson(await Backend.Book(booking, CancellationToken.None), booking, "referenceUsed");
        }

        Assert.That(await Book(Direction.Debit, account, NzdOf(5m), reference), Is.InstanceOf<BookingAnswer.TryAgainLater>(), "the other direction alone");
        Assert.That(await Book(Direction.Credit, another, NzdOf(5m), reference), Is.InstanceOf<BookingAnswer.TryAgainLater>(), "another account alone");
        Assert.That((await ItemsOf(account), await ItemsOf(another)), Is.EqualTo(before));
    }

    [Test]
    public async Task A_settlement_account_that_no_booking_can_go_against_is_for_a_person_and_no_refusal()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();
        var (missing, inUsd, withAccounts) = (GlAccountNumber.Of("NOT-IN-THE-CHART"), await Cash(Usd), await Deposits());

        foreach (var (settlement, word) in new[] { (missing, "unknownGlAccount"), (inUsd, "wrongCurrency"), (withAccounts, "missingAccount") })
        {
            SettlementAccounts["NZD"] = settlement.Value;
            var booking = Request(Direction.Credit, account, NzdOf(12.34m));

            AssertForAPerson(await Backend.Book(booking, CancellationToken.None), booking, settlement.Value, "NZD", word);
            Assert.That(await PostingOf(booking.Reference), Is.Null);
        }
    }

    [Test]
    public async Task With_no_settlement_account_for_the_currency_the_account_says_what_the_answer_is()
    {
        await OnTheSharedDatabase();
        await Settlement();
        var inUsd = await NewAccount(currency: Usd);

        await AssertRefused(RefusalReason.UnknownAccount, Direction.Credit, Nobodys(), Money.Of(12.34m, Usd));
        await AssertRefused(RefusalReason.CurrencyDiffers, Direction.Credit, await NewAccount(), Money.Of(12.34m, Usd));

        var booking = Request(Direction.Credit, inUsd, Money.Of(12.34m, Usd));
        AssertForAPerson(await Backend.Book(booking, CancellationToken.None), booking, "USD");
        Assert.That(await PostingOf(booking.Reference), Is.Null);
    }

    /// <summary>
    /// A booking names one account and gives no value date, so none of these can arise, and no store can make the core give one. The adapter guesses no refusal from it: it
    /// is asked here what it would answer.
    /// </summary>
    [TestCaseSource(nameof(ReasonsThatNoBookingHas))]
    public void A_reason_that_has_no_word_of_the_port_is_try_again_later_and_a_person_is_told(AccountPostingRefusal reason)
    {
        var booking = Request(Direction.Credit, AnAccount, NzdOf(12.34m));

        AssertForAPerson(new Booking(null!, null!, Rule, NewCoreSettings.From(_ => SettlementAccounts), ErrorLines.Enqueue).Refused(booking, reason), booking, reason.Word);
    }

    private static IEnumerable<AccountPostingRefusal> ReasonsThatNoBookingHas() =>
    [
        new AccountPostingRefusal.SameAccount(),
        new AccountPostingRefusal.ValueDateBeforeOpening(AnAccount, First),
        new AccountPostingRefusal.NotAMovement(PostingKind.Interest),
        new AccountPostingRefusal.UnusedSinceLaterDate(AnAccount, First),
    ];

    [Test]
    public async Task While_a_date_is_closing_it_is_try_again_later_and_the_same_booking_is_made_once_it_has_closed()
    {
        await InFastForward();
        await Settlement();
        var (account, reference) = (await NewAccount(), NewBooking());
        await StartAlone();

        Assert.That(await Book(Direction.Credit, account, NzdOf(12.34m), reference), Is.InstanceOf<BookingAnswer.TryAgainLater>());
        Assert.That(ErrorLines, Is.Empty, "a core that is closing its date is no fault");

        await OnDay(2);
        Assert.That(await Book(Direction.Credit, account, NzdOf(12.34m), reference), Is.EqualTo(Booked));
        Assert.That(((Movement)(await ItemsOf(account)).Single()).BookingDate, Is.EqualTo(Day(2)));
    }

    [Test]
    public async Task A_core_with_no_business_date_is_try_again_later()
    {
        await Empty();

        Assert.That(await Book(Direction.Credit, Nobodys(), NzdOf(1m)), Is.InstanceOf<BookingAnswer.TryAgainLater>());
        Assert.That(ErrorLines, Is.Empty);
    }

    [Test]
    public async Task A_lock_that_was_not_granted_in_time_is_try_again_later()
    {
        await OnTheSharedDatabase();
        await Settlement();
        var (account, reference) = (await NewAccount(), NewBooking());
        var booking = Request(Direction.Credit, account, NzdOf(1m), reference);

        await using (await HeldBalance.AsAPosting(Database, account))
        {
            Assert.That(await WaitingFor(Brief).Book(booking, CancellationToken.None), Is.InstanceOf<BookingAnswer.TryAgainLater>());
        }

        Assert.That(ErrorLines, Is.Empty);
        Assert.That(await Backend.Book(booking, CancellationToken.None), Is.EqualTo(Booked));
    }

    [TestCase("NZD")]
    [TestCase("USD")]
    public async Task A_store_that_failed_is_try_again_later_with_the_type_of_the_exception_and_none_of_its_text(string currency)
    {
        await OnTheSharedDatabase();
        var booking = Request(Direction.Credit, Nobodys(), Money.Of(12.34m, Currency.FromCode(currency)));

        Assert.That(
            await WithNoStore.Book(booking, CancellationToken.None),
            Is.EqualTo(new BookingAnswer.TryAgainLater("The store of the new core failed: SqlException")),
            "with a settlement account for the currency, and with none");
        Assert.That(ErrorLines, Is.Empty, "whoever called the port logs it");
    }

    [Test]
    public async Task A_call_that_its_caller_has_cancelled_is_cancelled_and_no_answer()
    {
        await OnTheSharedDatabase();
        await Settlement();
        var booking = Request(Direction.Credit, await NewAccount(), NzdOf(1m));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        Assert.That(async () => await Backend.Book(booking, cancelled.Token), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(await PostingOf(booking.Reference), Is.Null);
    }
}
