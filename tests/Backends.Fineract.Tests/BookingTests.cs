using System.Globalization;
using System.Text.Json;
using MyBank.Backends.Fineract.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.FineractStandIn;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract.Tests;

/// <summary>CH4 R35 to R39 and R41, and CH10 R7: how the adapter books, once for one booking reference, and what it tells of a refusal.</summary>
public sealed class BookingTests : AdapterFixture
{
    private const string Reference = "MB-5f7a0c1d2e3b4a5968778695a4b3c2d1";
    private const string InTheFuture = "error.msg.savingsaccount.transaction.in.the.future";

    private static readonly BookingAnswer Booked = new BookingAnswer.Booked();
    private static readonly BookingAnswer LackOfMoney = new BookingAnswer.Refused(RefusalReason.InsufficientFunds);

    private static BookingRequest Booking(decimal amount = 600m, Direction direction = Direction.Debit, string currency = "NZD", string number = Number, string reference = Reference) =>
        BookingRequest.Of(AccountNumber.Of(number), direction, Money.Of(amount, Currency.FromCode(currency)), BookingReference.Of(reference));

    private static Task<BookingAnswer> Book(FineractBackend backend, BookingRequest? booking = null) => backend.Book(booking ?? Booking(), CancellationToken.None);

    /// <summary>A stand-in whose account holds 1,000.00, and no request sent yet.</summary>
    private async Task<Bank> Rich()
    {
        var bank = await OpenBank();
        bank.Account.Deposit(1000m);
        return bank;
    }

    private static void AssertLater(BookingAnswer answer)
    {
        Assert.That(answer, Is.InstanceOf<BookingAnswer.TryAgainLater>());
        var reason = ((BookingAnswer.TryAgainLater)answer).Reason;
        Assert.That(reason, Is.Not.Empty.And.Not.Contain("does not book yet"));
        AssertClean(reason);
    }

    private static IEnumerable<string> Sent(Bank bank) => bank.StandIn.Requests.Select(request => request.ToString());

    private static List<StandInRequest> Writes(Bank bank) => [.. bank.StandIn.Requests.Where(Bank.IsWrite)];

    private static List<StandInTransaction> Under(Bank bank, string reference = Reference) => [.. bank.Account.Transactions.Where(tx => tx.ExternalId == reference)];

    // ---- One response at a time, canned (R50) ----

    /// <summary>What Fineract answers before a write: the reference is not there, the account, the date, the payment types.</summary>
    private CannedHandler BeforeTheWrite() => Handler
        .ThenCanned(404, Canned.NoSuchReference)
        .ThenCanned(200, Canned.Account)
        .ThenCanned(200, Canned.BusinessDate)
        .ThenCanned(200, Canned.PaymentTypes);

    [Test]
    public async Task The_answer_of_Fineract_to_a_withdrawal_and_to_a_deposit_is_booked()
    {
        using var backend = CannedBackend();
        BeforeTheWrite().ThenCanned(200, Canned.Withdrawal);
        var debit = await Book(backend);
        BeforeTheWrite().ThenCanned(200, Canned.Deposit);
        var credit = await Book(backend, Booking(direction: Direction.Credit));

        Assert.That((debit, credit), Is.EqualTo((Booked, Booked)));
        Assert.That(Handler.Sent.Where(request => request.Method == "POST").Select(request => request.Url), Is.EqualTo(new[]
        {
            $"http://fineract.test/api/v1/savingsaccounts/external-id/{Number}/transactions?command=withdrawal",
            $"http://fineract.test/api/v1/savingsaccounts/external-id/{Number}/transactions?command=deposit",
        }));
    }

    [Test]
    public async Task The_refusal_for_lack_of_money_is_refused_and_the_same_refusal_of_a_deposit_is_not()
    {
        using var backend = CannedBackend();
        BeforeTheWrite().ThenCanned(403, Canned.LackOfMoney).ThenCanned(404, Canned.NoSuchReference);
        Assert.That(await Book(backend), Is.EqualTo(LackOfMoney));
        Assert.That(Errors, Is.Empty);

        BeforeTheWrite().ThenCanned(403, Canned.LackOfMoney);
        AssertLater(await Book(backend, Booking(direction: Direction.Credit)));
        Assert.That(Errors, Has.Count.EqualTo(1));
    }

    [TestCase(Direction.Debit)]
    [TestCase(Direction.Credit)]
    public async Task An_account_that_Fineract_does_not_have_is_told_by_the_look_and_nothing_more_is_asked(Direction direction)
    {
        using var backend = CannedBackend();
        Handler.ThenCanned(404, Canned.NoSuchAccountToTheLook);

        AssertRefused(await Book(backend, Booking(direction: direction, number: Canned.UnknownNumber)), RefusalReason.UnknownAccount);

        Assert.That(Handler.Sent.Select(request => request.Method), Is.EqualTo(new[] { "GET" }));
    }

    [TestCase(Direction.Debit)]
    [TestCase(Direction.Credit)]
    public async Task An_account_that_is_gone_when_it_is_read_is_unknown(Direction direction)
    {
        using var backend = CannedBackend();
        Handler.ThenCanned(404, Canned.NoSuchReference).ThenCanned(404, Canned.UnknownAccount);

        AssertRefused(await Book(backend, Booking(direction: direction)), RefusalReason.UnknownAccount);

        Assert.That(Handler.Sent.Select(request => request.Method), Is.EqualTo(new[] { "GET", "GET" }));
    }

    private static IEnumerable<TestCaseData> RefusedWrites()
    {
        yield return new TestCaseData(Direction.Debit, "closed", 400, RefusalReason.AccountClosed);
        yield return new TestCaseData(Direction.Credit, "closed", 400, RefusalReason.AccountClosed);
        yield return new TestCaseData(Direction.Debit, "blocked", 403, RefusalReason.AccountBlocked);
        yield return new TestCaseData(Direction.Credit, "blocked", 403, RefusalReason.AccountBlocked);
        yield return new TestCaseData(Direction.Debit, "debits-blocked", 403, RefusalReason.AccountBlocked);
        yield return new TestCaseData(Direction.Credit, "credits-blocked", 403, RefusalReason.AccountBlocked);
        yield return new TestCaseData(Direction.Debit, "unknown-account", 404, RefusalReason.UnknownAccount);
        yield return new TestCaseData(Direction.Credit, "unknown-account", 404, RefusalReason.UnknownAccount);
    }

    private static string CommandOf(Direction direction) => direction == Direction.Debit ? "withdrawal" : "deposit";

    [TestCaseSource(nameof(RefusedWrites))]
    public async Task A_write_that_the_account_does_not_take_is_refused_once_the_reference_was_not_found_again(Direction direction, string how, int status, RefusalReason reason)
    {
        using var backend = CannedBackend();
        BeforeTheWrite().ThenCanned(status, Canned.RefusedWrite(CommandOf(direction), how));
        if (reason != RefusalReason.UnknownAccount)
        {
            Handler.ThenCanned(404, Canned.NoSuchReference);
        }

        AssertRefused(await Book(backend, Booking(direction: direction)), reason);

        Assert.That(Handler.Sent.Count(request => request.Method == "POST"), Is.EqualTo(1));
    }

    [TestCase(Direction.Debit, "closed", 400)]
    [TestCase(Direction.Credit, "closed", 400)]
    [TestCase(Direction.Debit, "blocked", 403)]
    [TestCase(Direction.Credit, "credits-blocked", 403)]
    public async Task After_such_a_refusal_a_booking_that_is_found_is_booked_and_with_no_answer_it_is_try_again_later(Direction direction, string how, int status)
    {
        using var backend = CannedBackend();
        var (amount, reference, found) = direction == Direction.Debit
            ? (600.50m, Canned.WithdrawnReference, Canned.Withdrawn)
            : (250m, Canned.UndoneReference, Canned.Undone);
        BeforeTheWrite().ThenCanned(status, Canned.RefusedWrite(CommandOf(direction), how)).ThenCanned(200, found);
        Assert.That(await Book(backend, Booking(amount, direction, reference: reference)), Is.EqualTo(Booked));

        BeforeTheWrite().ThenCanned(status, Canned.RefusedWrite(CommandOf(direction), how)).Then(500, "{\"status\":500}");
        AssertLater(await Book(backend, Booking(direction: direction)));
    }

    /// <summary>Fineract does not send these. A refusal that says nothing of the direction is not guessed at (CH10 R6).</summary>
    [TestCase(Direction.Credit, "withdrawal", "debits-blocked")]
    [TestCase(Direction.Debit, "deposit", "credits-blocked")]
    public async Task The_refusal_of_the_other_direction_is_no_refusal(Direction direction, string command, string how)
    {
        using var backend = CannedBackend();
        BeforeTheWrite().ThenCanned(403, Canned.RefusedWrite(command, how));

        AssertLater(await Book(backend, Booking(direction: direction)));

        Assert.That(Errors, Has.Count.EqualTo(1));
    }

    /// <summary>Refused for the reason, and no line for the log: the caller records the refusal, and logs it (CH10 R7).</summary>
    private void AssertRefused(BookingAnswer answer, RefusalReason reason)
    {
        Assert.That(answer, Is.EqualTo(new BookingAnswer.Refused(reason)));
        Assert.That(Errors.Concat(Warnings), Is.Empty);
    }

    [Test]
    public async Task A_withdrawal_that_was_booked_is_found_by_its_reference_and_one_that_was_undone_too()
    {
        using var backend = CannedBackend();

        Handler.ThenCanned(200, Canned.Withdrawn);
        Assert.That(await Book(backend, Booking(600.50m, reference: Canned.WithdrawnReference)), Is.EqualTo(Booked));
        Handler.ThenCanned(200, Canned.Undone);
        Assert.That(await Book(backend, Booking(250m, Direction.Credit, reference: Canned.UndoneReference)), Is.EqualTo(Booked));

        Assert.That(Handler.Sent, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task An_external_id_in_use_is_looked_for_once_more()
    {
        using var backend = CannedBackend();
        BeforeTheWrite().ThenCanned(403, Canned.ExternalIdInUse).ThenCanned(200, Canned.Withdrawn);
        Assert.That(await Book(backend, Booking(600.50m, reference: Canned.WithdrawnReference)), Is.EqualTo(Booked));

        BeforeTheWrite().ThenCanned(403, Canned.ExternalIdInUse).ThenCanned(404, Canned.NoSuchReference);
        AssertLater(await Book(backend));
    }

    [Test]
    public async Task After_a_refusal_for_lack_of_money_the_reference_is_looked_for_once_more()
    {
        using var backend = CannedBackend();
        BeforeTheWrite().ThenCanned(403, Canned.LackOfMoney).ThenCanned(200, Canned.Withdrawn);

        Assert.That(await Book(backend, Booking(600.50m, reference: Canned.WithdrawnReference)), Is.EqualTo(Booked));
    }

    [Test]
    public async Task With_no_answer_to_the_second_look_a_debit_is_not_refused()
    {
        using var backend = CannedBackend();
        BeforeTheWrite().ThenCanned(403, Canned.LackOfMoney).Then(500, "{\"status\":500}");

        AssertLater(await Book(backend));
    }

    [Test]
    public async Task A_conflict_is_sent_again()
    {
        using var backend = CannedBackend();
        BeforeTheWrite().ThenCanned(409, Canned.Conflict).ThenCanned(200, Canned.Withdrawal);

        Assert.That(await Book(backend), Is.EqualTo(Booked));

        var writes = Handler.Sent.Where(request => request.Method == "POST").Select(request => request.Body).ToList();
        Assert.That(writes, Has.Count.EqualTo(2));
        Assert.That(writes[1], Is.EqualTo(writes[0]));
    }

    [TestCase(200, "not JSON")]
    [TestCase(500, "{\"status\":500}")]
    [TestCase(401, "{\"status\":401}")]
    public async Task An_answer_to_a_write_that_cannot_be_read_is_try_again_later_with_a_line_at_level_Error(int status, string body)
    {
        using var backend = CannedBackend();
        BeforeTheWrite().Then(status, body);

        AssertLater(await Book(backend));

        Assert.That(Errors, Has.Count.EqualTo(1));
        Assert.That(Errors[0], Does.Contain(status.ToString(CultureInfo.InvariantCulture)));
    }

    // ---- Several requests, against the stand-in ----

    [Test]
    public async Task A_debit_is_one_withdrawal_with_the_booking_reference_as_its_external_id()
    {
        var bank = await Rich();

        Assert.That(await Book(bank.Backend), Is.EqualTo(Booked));

        Assert.That(Sent(bank), Is.EqualTo(new[]
        {
            $"GET /savingsaccounts/external-id/{Number}/transactions/external-id/{Reference}",
            $"GET /savingsaccounts/external-id/{Number}",
            "GET /businessdate",
            "GET /paymenttypes",
            $"POST /savingsaccounts/external-id/{Number}/transactions?command=withdrawal",
        }));
        var write = Writes(bank).Single();
        Assert.That(write.Headers["Content-Type"], Is.EqualTo("application/json"));
        Assert.That(write.Body, Is.EqualTo(
            "{\"transactionDate\":\"2026-12-06\",\"transactionAmount\":600.00,\"paymentTypeId\":1,\"externalId\":\"" + Reference + "\",\"dateFormat\":\"yyyy-MM-dd\",\"locale\":\"en\"}"));
        Assert.That(
            Under(bank).Select(tx => (tx.Kind, tx.Amount, tx.Date)),
            Is.EqualTo(new[] { (TransactionKind.Withdrawal, 600m, new DateOnly(2026, 12, 6)) }));
        Assert.That(bank.Account.Balance, Is.EqualTo(400m));
        Assert.That(Errors.Concat(Warnings), Is.Empty);
    }

    [Test]
    public async Task A_credit_is_a_deposit_and_the_payment_type_is_found_by_its_name()
    {
        var bank = await Rich();
        bank.StandIn.MoneyTransferId = 7;

        Assert.That(await Book(bank.Backend, Booking(direction: Direction.Credit)), Is.EqualTo(Booked));

        Assert.That(Writes(bank).Single().Parameter("command"), Is.EqualTo("deposit"));
        Assert.That(Writes(bank).Single().Body, Does.Contain("\"paymentTypeId\":7"));
        Assert.That(Under(bank).Select(tx => (tx.Kind, tx.Amount)), Is.EqualTo(new[] { (TransactionKind.Deposit, 600m) }));
    }

    [TestCase("JPY", 0, "1050")]
    [TestCase("KWD", 3, "1.234")]
    [SetCulture("de-DE")]
    public async Task An_amount_is_written_with_the_decimal_places_of_its_currency(string currency, int places, string amount)
    {
        var standIn = await StartStandIn();
        var account = standIn.AddAccount(Number, standIn.AddProduct("C" + currency, currency, places, controlAccountId: 3));
        account.Deposit(5000m);

        var answer = await Book(BackendOf(standIn.BaseAddress), Booking(decimal.Parse(amount, CultureInfo.InvariantCulture), currency: currency));

        Assert.That(answer, Is.EqualTo(Booked));
        using var body = JsonDocument.Parse(standIn.Requests.Single(Bank.IsWrite).Body);
        Assert.That(body.RootElement.GetProperty("transactionAmount").GetRawText(), Is.EqualTo(amount));
    }

    [Test]
    public async Task Asked_again_it_looks_and_books_nothing()
    {
        var bank = await Rich();
        await Book(bank.Backend);
        var before = bank.StandIn.Requests.Count;

        Assert.That(await Book(bank.Backend), Is.EqualTo(Booked));

        Assert.That(bank.StandIn.Requests.Skip(before).Select(Bank.IsBookingLook), Is.EqualTo(new[] { true }));
        Assert.That(Under(bank), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_debit_the_account_does_not_hold_is_refused_and_booked_once_the_money_is_there()
    {
        var bank = await Rich();

        Assert.That(await Book(bank.Backend, Booking(1000.01m)), Is.EqualTo(LackOfMoney));
        Assert.That(Under(bank), Is.Empty);
        bank.Account.Deposit(1m);

        Assert.That(await Book(bank.Backend, Booking(1000.01m)), Is.EqualTo(Booked));
        Assert.That(Errors, Is.Empty);
    }

    [Test]
    public async Task Money_on_hold_is_not_there_for_a_debit()
    {
        var bank = await Rich();
        bank.Account.Hold(500m);

        Assert.That(await Book(bank.Backend), Is.EqualTo(LackOfMoney));
    }

    [TestCase(1)]
    [TestCase(2)]
    public async Task After_a_conflict_the_write_is_sent_again_and_booked_once(int conflicts)
    {
        var bank = await Rich();
        bank.StandIn.AnswerNextWriteWithConflict(conflicts);

        Assert.That(await Book(bank.Backend), Is.EqualTo(Booked));

        Assert.That(Writes(bank), Has.Count.EqualTo(conflicts + 1));
        Assert.That(Under(bank), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task After_three_conflicts_it_gives_up_for_now()
    {
        var bank = await Rich();
        bank.StandIn.AnswerNextWriteWithConflict(3);

        AssertLater(await Book(bank.Backend));

        Assert.That(Writes(bank), Has.Count.EqualTo(3));
        Assert.That(Under(bank), Is.Empty);
    }

    [Test]
    public async Task A_write_whose_answer_is_lost_is_not_sent_again_and_the_next_call_finds_it()
    {
        var bank = await Rich();
        bank.StandIn.BookNextWriteAndGiveNoResponse();

        var asked = Book(bank.Backend);
        await Until(() => Under(bank).Count == 1 || asked.IsCompleted);
        Time.Advance(TimeSpan.FromSeconds(30));

        AssertLater(await asked);
        Assert.That(Writes(bank), Has.Count.EqualTo(1));
        Assert.That(Errors, Is.Empty);
        Assert.That(await Book(bank.Backend), Is.EqualTo(Booked));
        Assert.That(Writes(bank), Has.Count.EqualTo(1));
        Assert.That(Under(bank), Has.Count.EqualTo(1));
    }

    /// <summary>The account holds 1,000.00: a second debit of 400.00 is covered, and one of 600.00 is not.</summary>
    [TestCase(400)]
    [TestCase(600)]
    public async Task A_reference_that_is_booked_between_the_look_and_the_write_is_booked_once(decimal amount)
    {
        var bank = await Rich();
        bank.StandIn.Before(Bank.IsWrite, () => bank.Account.Withdraw(amount, externalId: Reference));

        Assert.That(await Book(bank.Backend, Booking(amount)), Is.EqualTo(Booked));

        Assert.That(bank.StandIn.Requests.Count(Bank.IsBookingLook), Is.EqualTo(2));
        Assert.That(Under(bank), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_reference_that_is_booked_after_a_conflict_is_booked_once()
    {
        var bank = await Rich();
        bank.StandIn.AnswerNextWriteWithConflict();
        bank.StandIn.Before(Bank.IsWrite, () => bank.Account.Withdraw(600m, externalId: Reference), nth: 2);

        Assert.That(await Book(bank.Backend), Is.EqualTo(Booked));

        Assert.That(Writes(bank), Has.Count.EqualTo(2));
        Assert.That(Under(bank), Has.Count.EqualTo(1));
    }

    private static IEnumerable<TestCaseData> OtherContent()
    {
        yield return new TestCaseData((Action<StandInAccount>)(account => account.Deposit(600m, externalId: Reference))).SetName("The reference holds a deposit");
        yield return new TestCaseData((Action<StandInAccount>)(account => account.Withdraw(600.01m, externalId: Reference))).SetName("The reference holds another amount");
    }

    [TestCaseSource(nameof(OtherContent))]
    public async Task A_reference_that_holds_another_booking_is_never_answered_booked(Action<StandInAccount> book)
    {
        var bank = await Rich();
        book(bank.Account);

        AssertLater(await Book(bank.Backend));

        Assert.That(Errors, Has.Count.EqualTo(1));
        Assert.That(Errors[0], Does.Contain(Reference));
        Assert.That(Writes(bank), Is.Empty);
    }

    [Test]
    public async Task A_booking_that_was_undone_was_booked()
    {
        var bank = await Rich();
        bank.Account.Undo(bank.Account.Withdraw(600m, externalId: Reference));

        Assert.That(await Book(bank.Backend), Is.EqualTo(Booked));

        Assert.That(Writes(bank), Is.Empty);
    }

    [TestCase(Direction.Debit)]
    [TestCase(Direction.Credit)]
    public async Task An_account_Fineract_lacks_and_an_amount_in_another_currency_are_refused_and_never_sent(Direction direction)
    {
        var bank = await Rich();

        AssertRefused(await Book(bank.Backend, Booking(direction: direction, number: "99-0001-0099999-000")), RefusalReason.UnknownAccount);
        AssertRefused(await Book(bank.Backend, Booking(direction: direction, currency: "USD")), RefusalReason.CurrencyDiffers);

        Assert.That(Writes(bank), Is.Empty);
    }

    [TestCase(Direction.Debit)]
    [TestCase(Direction.Credit)]
    public async Task An_account_that_was_blocked_takes_the_same_booking_once_the_block_is_off_and_a_closed_one_takes_none(Direction direction)
    {
        var bank = await Rich();
        bank.Account.Block(AccountBlock.Both);
        AssertRefused(await Book(bank.Backend, Booking(direction: direction)), RefusalReason.AccountBlocked);
        Assert.That(Under(bank), Is.Empty);

        bank.Account.Unblock();
        Assert.That(await Book(bank.Backend, Booking(direction: direction)), Is.EqualTo(Booked));

        bank.Account.Close();
        AssertRefused(await Book(bank.Backend, Booking(direction: direction, reference: "MB-" + new string('0', 32))), RefusalReason.AccountClosed);
        Assert.That(await Book(bank.Backend, Booking(direction: direction)), Is.EqualTo(Booked), "it was booked before the account was closed");
    }

    [Test]
    public async Task With_no_payment_type_of_that_name_or_no_business_date_nothing_is_sent()
    {
        var bank = await Rich();
        bank.StandIn.MoneyTransferId = null;
        AssertLater(await Book(bank.Backend));
        bank.StandIn.MoneyTransferId = 1;
        bank.StandIn.BusinessDate = null;
        AssertLater(await Book(bank.Backend));

        Assert.That(Writes(bank), Is.Empty);
    }

    [Test]
    public async Task A_refusal_the_adapter_has_no_rule_for_is_no_rejection_and_says_its_codes_at_level_Error()
    {
        var bank = await Rich();
        bank.StandIn.AnswerNextWith(
            400,
            "{\"userMessageGlobalisationCode\":\"validation.msg.validation.errors.exist\",\"defaultUserMessage\":\"Validation errors exist.\",\"errors\":[{\"defaultUserMessage\":\"duplicate key\",\"userMessageGlobalisationCode\":\"" + InTheFuture + "\"}]}",
            Bank.IsWrite);

        AssertLater(await Book(bank.Backend));

        Assert.That(Errors, Has.Count.EqualTo(1));
        Assert.That(Errors[0], Does.Contain("400").And.Contain("validation.msg.validation.errors.exist").And.Contain(InTheFuture));
        Assert.That(Writes(bank), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task With_Fineract_out_of_reach_before_the_look_and_before_the_write_it_is_try_again_later()
    {
        var bank = await Rich();
        bank.StandIn.GoAway();
        AssertLater(await Book(bank.Backend));
        bank.StandIn.ComeBack();
        bank.StandIn.Before(Bank.IsWrite, bank.StandIn.GoAway);
        AssertLater(await Book(bank.Backend));

        Assert.That(Under(bank), Is.Empty);
        Assert.That(Errors, Is.Empty);
    }
}
