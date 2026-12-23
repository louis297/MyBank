using System.Text.Json;
using MyBank.FineractStandIn.Tests.Support;

namespace MyBank.FineractStandIn.Tests;

/// <summary>CH4 R49 and CH10 R9: each row of the table "The stand-in's bookings", and the three hooks for a write.</summary>
public sealed class BookingTests
{
    private const string One = "MB-00000000000000000000000000000001";
    private const string Two = "MB-00000000000000000000000000000002";
    private const string Invalid = "validation.msg.validation.errors.exist";
    private const string NotFound = "error.msg.resource.not.found";

    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(300);

    private static string Look(string reference, string number = Bank.Number) => $"/savingsaccounts/external-id/{number}/transactions/external-id/{reference}";

    [Test]
    public async Task The_payment_types_have_Money_Transfer_under_the_id_the_test_chose_or_not_at_all()
    {
        await using var bank = await Bank.Open();
        bank.StandIn.MoneyTransferId = 7;
        var chosen = await bank.Call.Send("/paymenttypes");
        bank.StandIn.MoneyTransferId = null;
        var none = await bank.Call.Send("/paymenttypes");

        Assert.That((chosen.Status, none.Status), Is.EqualTo((200, 200)));
        Assert.That(
            chosen.Body.EnumerateArray().Select(type => (type.GetProperty("id").GetInt64(), type.GetProperty("name").GetString())),
            Has.Member((7L, "Money Transfer")));
        Assert.That(none.Body.EnumerateArray().Select(type => type.GetProperty("name").GetString()), Has.No.Member("Money Transfer"));
    }

    [Test]
    public async Task A_write_makes_what_the_librarys_deposit_and_withdrawal_make_with_its_external_id()
    {
        await using var bank = await Bank.Open();

        var deposit = await bank.Call.Write("deposit", "1000.00", One);
        var withdrawal = await bank.Call.Write("withdrawal", "600.00", Two, date: "2026-12-05");
        var bare = await bank.Call.Write("deposit", "5.00");

        Assert.That(new[] { deposit.Status, withdrawal.Status, bare.Status }, Is.All.EqualTo(200));
        Assert.That(
            new[] { deposit, withdrawal, bare }.Select(answer => (answer.Body.GetProperty("savingsId").GetInt64(), answer.Body.GetProperty("resourceId").GetInt64())),
            Is.EqualTo(new[] { (bank.Account.Id, 1L), (bank.Account.Id, 2L), (bank.Account.Id, 3L) }));
        Assert.That(
            bank.Account.Transactions.Select(tx => (tx.Id, tx.Kind, tx.Amount, tx.ExternalId)),
            Is.EqualTo(new[]
            {
                (1L, TransactionKind.Deposit, 1000m, (string?)One),
                (2L, TransactionKind.Withdrawal, 600m, Two),
                (3L, TransactionKind.Deposit, 5m, null),
            }));
        Assert.That(await bank.Call.Journal(bank.Account), Is.EqualTo(new[]
        {
            "1 S1 CREDIT 1000.000000 [2026,12,6] [2026,12,6] deposit",
            "2 S2 DEBIT 600.000000 [2026,12,5] [2026,12,6] withdrawal",
            "3 S3 CREDIT 5.000000 [2026,12,6] [2026,12,6] deposit",
        }));
        Assert.That(await bank.Call.Balance(bank.Account), Is.EqualTo("405.000000"));
    }

    [Test]
    public async Task A_withdrawal_of_more_than_the_available_balance_is_refused_403_and_books_nothing()
    {
        await using var bank = await Bank.Open();
        bank.Account.Deposit(1000m);
        bank.Account.Hold(500m);

        var refused = await bank.Call.Write("withdrawal", "500.01", One);
        var booked = await bank.Call.Write("withdrawal", "500.00", Two);

        Assert.That(refused.Status, Is.EqualTo(403));
        Assert.That(
            Caller.Codes(refused.Body),
            Is.EqualTo(new[] { "validation.msg.domain.rule.violation", "error.msg.savingsaccount.transaction.insufficient.account.balance" }));
        Assert.That(booked.Status, Is.EqualTo(200));
        Assert.That(bank.Account.Transactions.Select(tx => tx.ExternalId), Has.No.Member(One));
    }

    [Test]
    public async Task An_external_id_in_use_is_refused_403_on_any_account_after_an_undo_too_and_uses_up_an_id()
    {
        await using var bank = await Bank.Open();
        bank.StandIn.AddAccount("99-0001-0000010-000", bank.Product);
        var first = bank.Account.Deposit(10m, externalId: One);
        bank.Account.Undo(first);

        var same = await bank.Call.Write("deposit", "10.00", One);
        var other = await bank.Call.Write("deposit", "10.00", One, number: "99-0001-0000010-000");
        var next = await bank.Call.Write("deposit", "10.00", Two);

        Assert.That((same.Status, other.Status, next.Status), Is.EqualTo((403, 403, 200)));
        Assert.That(Caller.Codes(same.Body), Is.EqualTo(new[] { "error.msg.data.integrity.issue", "error.msg.data.integrity.issue" }));
        Assert.That(next.Body.GetProperty("resourceId").GetInt64(), Is.EqualTo(first + 3));
        Assert.That(bank.Account.Transactions, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task A_write_that_Fineract_refuses_for_its_form_is_refused_and_books_nothing()
    {
        await using var bank = await Bank.Open();

        var future = await bank.Call.Write("deposit", "1.00", One, date: "2026-12-07");
        var zero = await bank.Call.Write("deposit", "0", One);
        var negative = await bank.Call.Write("deposit", "-1.00", One);
        var untyped = await bank.Call.Write("deposit", "1.00", One, paymentType: null);
        var nowhere = await bank.Call.Write("deposit", "1.00", One, number: "99-0001-0099999-000");

        Assert.That(new[] { future.Status, zero.Status, negative.Status, untyped.Status, nowhere.Status }, Is.EqualTo(new[] { 400, 400, 400, 400, 404 }));
        Assert.That(Caller.Codes(future.Body), Is.EqualTo(new[] { Invalid, "error.msg.savingsaccount.transaction.in.the.future" }));
        Assert.That(Caller.Codes(zero.Body), Is.EqualTo(new[] { Invalid, "validation.msg.savingsaccount.transaction.transactionAmount.not.greater.than.zero" }));
        Assert.That(Caller.Codes(negative.Body), Is.EqualTo(Caller.Codes(zero.Body)));
        Assert.That(Caller.Codes(untyped.Body), Is.EqualTo(new[] { Invalid, "validation.msg.savingsaccount.transaction.paymentTypeId.cannot.be.blank" }));
        Assert.That(Caller.Codes(nowhere.Body)[0], Is.EqualTo(NotFound));
        Assert.That(bank.Account.Transactions, Is.Empty);
    }

    [TestCase(AccountBlock.Debits, "deposit", "blockDebit")]
    [TestCase(AccountBlock.Credits, "withdrawal", "blockCredit")]
    public async Task On_an_account_that_is_blocked_for_one_side_the_other_is_booked_and_its_read_shows_the_block(AccountBlock block, string command, string shown)
    {
        await using var bank = await Bank.Open();
        bank.Account.Deposit(100m);
        bank.Account.Block(block);

        var (status, _) = await bank.Call.Write(command, "10.00", One);
        var read = await bank.Call.Account(Bank.Number);
        bank.Account.Unblock();
        var after = await bank.Call.Account(Bank.Number);

        Assert.That(status, Is.EqualTo(200));
        Assert.That(Shown(read), Is.EqualTo(new[] { shown }));
        Assert.That(Shown(after), Is.EqualTo(new[] { "none" }));

        static IEnumerable<string> Shown(JsonElement account) => account.TryGetProperty("subStatus", out var subStatus)
            ? subStatus.EnumerateObject().Where(member => member.Value.ValueKind == JsonValueKind.True).Select(member => member.Name)
            : [];
    }

    [Test]
    public async Task A_closed_account_is_read_as_closed_and_what_was_booked_on_it_is_still_read()
    {
        await using var bank = await Bank.Open();
        bank.Account.Deposit(10m, externalId: One);
        bank.Account.Close();

        var status = (await bank.Call.Account(Bank.Number)).GetProperty("status");
        var look = await bank.Call.Send(Look(One));

        Assert.That((status.TryGetProperty("closed", out var closed) && closed.GetBoolean(), status.TryGetProperty("active", out var active) && active.GetBoolean()), Is.EqualTo((true, false)));
        Assert.That(look.Status, Is.EqualTo(200));
    }

    [TestCase("10.005", 10.00)]
    [TestCase("10.015", 10.02)]
    [TestCase("10.025", 10.02)]
    public async Task An_amount_with_too_many_decimal_places_is_booked_rounded_half_to_even(string sent, decimal booked)
    {
        await using var bank = await Bank.Open();

        var (status, _) = await bank.Call.Write("deposit", sent, One);

        Assert.That(status, Is.EqualTo(200));
        Assert.That(bank.Account.Transactions.Select(tx => tx.Amount), Is.EqualTo(new[] { booked }));
    }

    [Test]
    public async Task A_transaction_is_read_by_its_external_id_through_its_account_and_refused_otherwise()
    {
        await using var bank = await Bank.Open();
        bank.StandIn.AddAccount("99-0001-0000010-000", bank.Product);
        var id = bank.Account.Deposit(10m, externalId: One);

        var before = await bank.Call.Send(Look(One));
        bank.Account.Undo(id);
        var after = await bank.Call.Send(Look(One));
        var none = await bank.Call.Send(Look(Two));
        var elsewhere = await bank.Call.Send(Look(One, "99-0001-0000010-000"));

        Assert.That((before.Status, after.Status, none.Status, elsewhere.Status), Is.EqualTo((200, 200, 404, 404)));
        Assert.That(before.Body.GetProperty("reversed").GetBoolean(), Is.False);
        Assert.That(after.Body.GetProperty("reversed").GetBoolean(), Is.True);
        Assert.That(after.Body.GetProperty("id").GetInt64(), Is.EqualTo(id));
        Assert.That(Caller.Codes(none.Body), Is.EqualTo(new[] { NotFound, "error.msg.saving.account.trasaction.external.id.invalid" }));
        Assert.That(Caller.Codes(elsewhere.Body), Is.EqualTo(new[] { NotFound, "error.msg.saving.account.trasaction.id.invalid" }));
    }

    [Test]
    public async Task A_transaction_read_by_its_id_has_its_external_id_or_no_such_member()
    {
        await using var bank = await Bank.Open();
        var with = bank.Account.Deposit(10m, externalId: One);
        var without = bank.Account.Deposit(10m);

        var first = await bank.Call.Send($"/savingsaccounts/{bank.Account.Id}/transactions/{with}");
        var second = await bank.Call.Send($"/savingsaccounts/{bank.Account.Id}/transactions/{without}");
        var none = await bank.Call.Send($"/savingsaccounts/{bank.Account.Id}/transactions/99");

        Assert.That((first.Status, second.Status, none.Status), Is.EqualTo((200, 200, 404)));
        Assert.That(first.Body.GetProperty("externalId").GetString(), Is.EqualTo(One));
        Assert.That(second.Body.TryGetProperty("externalId", out _), Is.False);
        Assert.That(Caller.Codes(none.Body)[0], Is.EqualTo(NotFound));
    }

    [Test]
    public async Task PUT_and_DELETE_to_a_transaction_and_another_command_answer_404()
    {
        await using var bank = await Bank.Open();
        var id = bank.Account.Deposit(10m, externalId: One);
        var path = $"/savingsaccounts/{bank.Account.Id}/transactions/{id}";

        var answers = new[]
        {
            await bank.Call.Send(path, HttpMethod.Put, "{}"),
            await bank.Call.Send(path, HttpMethod.Delete),
            await bank.Call.Send(Look(One) + "?command=undo", HttpMethod.Post, "{}"),
            await bank.Call.Write("holdAmount", "1.00", Two),
        };

        Assert.That(answers.Select(answer => answer.Status), Is.All.EqualTo(404));
        Assert.That(answers.Select(answer => answer.Body.GetProperty("error").GetString()), Is.All.EqualTo("Not Found"));
        Assert.That(bank.Account.Transactions.Select(tx => (tx.Id, tx.Reversed)), Is.EqualTo(new[] { (id, false) }));
    }

    [Test]
    public async Task It_keeps_the_body_of_a_write()
    {
        await using var bank = await Bank.Open();

        await bank.Call.Write("deposit", "10.50", One);

        Assert.That(bank.StandIn.Requests.Single().Body, Does.Contain("\"transactionAmount\":10.50").And.Contain(One));
    }

    // ---- The hooks ----

    [Test]
    public async Task By_a_hook_the_next_writes_are_answered_with_the_conflict_and_book_nothing()
    {
        await using var bank = await Bank.Open();
        bank.StandIn.AnswerNextWriteWithConflict(2);

        var read = await bank.Call.Send("/businessdate");
        var first = await bank.Call.Write("deposit", "10.00", One);
        var second = await bank.Call.Write("deposit", "10.00", One);
        Assert.That(bank.Account.Transactions, Is.Empty);
        var third = await bank.Call.Write("deposit", "10.00", One);

        Assert.That((read.Status, first.Status, second.Status, third.Status), Is.EqualTo((200, 409, 409, 200)));
        Assert.That(Caller.Codes(first.Body), Is.EqualTo(new[] { "error.msg.platform.service.query.conflict" }));
        Assert.That(bank.Account.Transactions, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task By_a_hook_the_next_write_is_booked_and_given_no_response()
    {
        await using var bank = await Bank.Open();
        bank.StandIn.BookNextWriteAndGiveNoResponse();

        using var limit = new CancellationTokenSource(Short);
        var lost = bank.Call.Write("deposit", "10.00", One, token: limit.Token);

        Assert.That(async () => await lost, Throws.InstanceOf<OperationCanceledException>());
        Assert.That(bank.Account.Transactions.Select(tx => tx.ExternalId), Is.EqualTo(new[] { One }));
        Assert.That((await bank.Call.Write("deposit", "10.00", Two)).Status, Is.EqualTo(200));
    }

    [Test]
    public async Task By_a_hook_every_write_is_held_back_until_the_test_lets_it_go_and_reads_are_answered()
    {
        await using var bank = await Bank.Open();
        bank.StandIn.HoldWritesBack();

        var first = bank.Call.Write("deposit", "10.00", One);
        var second = bank.Call.Write("deposit", "10.00", Two);
        await Task.Delay(Short);
        Assert.That((first.IsCompleted, second.IsCompleted), Is.EqualTo((false, false)));
        Assert.That(bank.Account.Transactions, Is.Empty);
        Assert.That((await bank.Call.Send("/businessdate")).Status, Is.EqualTo(200));

        bank.StandIn.LetWritesGo();

        Assert.That(((await first).Status, (await second).Status), Is.EqualTo((200, 200)));
        Assert.That(bank.Account.Transactions, Has.Count.EqualTo(2));
    }
}
