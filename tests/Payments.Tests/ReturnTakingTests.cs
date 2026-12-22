using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;

namespace MyBank.Payments.Tests;

/// <summary>CH6 R13 to R15, and R20 for the record: what is recorded of a return instruction, and what the bank answers itself.</summary>
public sealed class ReturnTakingTests : GoingBackFixture
{
    /// <summary>The backend gives no answer: what these tests read is the record alone.</summary>
    [SetUp]
    public void NoAnswer() => Backend.Answer = OutOfReach;

    [Test]
    public async Task A_first_return_instruction_is_recorded_with_its_debit_and_the_state_received()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);

        await SendBack(instruction, inward);

        var kept = await TheOne();
        var record = kept.Record;
        Assert.That(
            (record.CorporateCustomerId, record.InstructionId, record.AccountNumber, record.ReturnOf, record.ReturnOfBooking, record.ReceivedAt),
            Is.EqualTo((Customer, instruction.InstructionId, inward.Payment.Account.Text, instruction.ReturnOf, inward.Credit.Text, Now)));
        Assert.That((record.Amount, record.Currency, record.PayeeName, record.PayeeAccount, record.Reference), Is.EqualTo(((Primitives.Money?)null, (Primitives.Currency?)null, (string?)null, (string?)null, (string?)null)));
        Assert.That(record.PaymentId, Does.Match("^[0-9a-f]{32}$"));
        var booking = kept.Bookings.Single();
        Assert.That((booking.Direction, booking.InwardPaymentId, booking.RecordedAt), Is.EqualTo(("debit", (string?)null, Now)));
        Assert.That(kept.ReturnDebits.Select(row => (row.BookingReference, row.InwardPaymentId, row.State, row.Since)), Is.EqualTo(new[] { (booking.BookingReference, inward.Id, "asking", Now) }));
        Assert.That((kept.States.Single().State, kept.Answers.Count), Is.EqualTo(("received", 0)));
    }

    [Test]
    public async Task The_same_again_records_nothing_more_whatever_booking_was_found()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
        await SendBack(instruction, inward);
        var first = await TheOne();
        Time.Advance(TimeSpan.FromSeconds(5));

        Assert.That((await SendBack(instruction, inward), await SendBack(instruction, found: null)), Is.EqualTo((Later, Later)));

        var again = await TheOne();
        Assert.That((again.Record.PaymentId, again.Record.ReceivedAt, again.Record.ReturnOfBooking), Is.EqualTo((first.Record.PaymentId, Now, inward.Credit.Text)));
        Assert.That(again.Bookings.Single().BookingReference, Is.EqualTo(first.Bookings.Single().BookingReference));
    }

    [Test]
    public async Task An_instruction_that_has_an_answer_is_given_it_again_also_with_no_booking_found()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
        await SendBack(instruction, inward);
        var id = (await TheOne()).Record.PaymentId;
        await EndsAs(instruction, "accepted");

        Assert.That((await SendBack(instruction, inward), await SendBack(instruction, found: null)), Is.EqualTo((Accepted(id), Accepted(id))));
    }

    // ---- Other content ----

    [Test]
    public async Task The_same_instruction_id_with_other_content_is_refused_and_changes_nothing()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
        await SendBack(instruction, inward);
        var before = await TheOne();

        Assert.That(await SendBack(instruction with { Account = Account() }, inward), Is.EqualTo(OtherContent), "another account");
        Assert.That(await SendBack(instruction with { ReturnOf = new string('0', 32) }, inward), Is.EqualTo(OtherContent), "another entry");
        Assert.That(await Take(Instruction() with { InstructionId = instruction.InstructionId, Account = instruction.Account }), Is.EqualTo(OtherContent), "a payment instruction");

        var after = await TheOne();
        Assert.That((after.Record.PaymentId, after.Record.AccountNumber, after.Record.ReturnOf), Is.EqualTo((before.Record.PaymentId, instruction.Account.Text, instruction.ReturnOf)));
        Assert.That((after.Bookings.Count, after.ReturnDebits.Count), Is.EqualTo((1, 1)));
        Assert.That(Log.Entries.Count(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("other content", StringComparison.Ordinal)), Is.EqualTo(3));
    }

    [Test]
    public async Task A_return_instruction_under_the_instruction_id_of_a_payment_instruction_is_other_content()
    {
        var inward = await Arrives();
        var payment = Instruction() with { Account = inward.Payment.Account };
        await Take(payment);

        Assert.That(await SendBack(ReturnFor(inward) with { InstructionId = payment.InstructionId }, inward), Is.EqualTo(OtherContent));

        Assert.That((await TheOne()).Record.PayeeName, Is.EqualTo("Harbour Supplies Ltd"));
        Assert.That((await InStore(inward)).ReturnDebits, Is.Empty);
    }

    [Test]
    public async Task The_same_instruction_id_of_another_corporate_customer_is_another_instruction()
    {
        var (inward, others) = (await Arrives(), await Arrives());
        var instruction = ReturnFor(inward);
        var other = NewCustomer();
        await SendBack(instruction, inward);
        await SendBack(instruction with { CorporateCustomerId = other, Account = others.Payment.Account }, others);

        Assert.That((await TheOne(other)).Record.PaymentId, Is.Not.EqualTo((await TheOne()).Record.PaymentId));
    }

    // ---- (a) No inward payment ----

    [Test]
    public async Task With_no_booking_found_it_is_rejected_with_AG09_and_no_backend_is_asked()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);

        var outcome = await SendBack(instruction, found: null);

        await AssertRejectedByTheBank(instruction, outcome, "AG09");
        Assert.That((await TheOne()).Record.ReturnOfBooking, Is.Null);
        Assert.That(await SendBack(instruction, inward), Is.EqualTo(outcome), "the answer stands, whatever is found later");
    }

    [Test]
    public async Task A_booking_that_is_not_the_credit_of_an_inward_payment_of_the_account_is_rejected_with_AG09()
    {
        var inward = await Arrives();
        var elsewhere = await Arrives();
        var payment = Instruction() with { Account = inward.Payment.Account };
        await Take(payment);
        await SendBack(ReturnFor(inward), inward);
        var debits = (await InStore(inward)).ReturnDebits;
        Assert.That(debits, Has.Count.EqualTo(1), "the inward payment is asked for");

        foreach (var (what, found) in new[]
        {
            ("no booking has it", "MB-" + new string('0', 32)),
            ("the debit of a payment instruction", (await InStore(payment))!.Bookings.Single().BookingReference),
            ("the credit that sends a payment back", await CreditThatSendsBack(payment)),
            ("a return debit", debits[0].BookingReference),
            ("the credit of an inward payment for another account", elsewhere.Credit.Text),
        })
        {
            var instruction = ReturnFor(inward);
            await AssertRejectedByTheBank(instruction, await SendBack(instruction, BookingReference.Of(found)), "AG09", what);
        }
    }

    // ---- (b) Gone back ----

    [Test]
    public async Task After_the_inward_payment_went_back_another_instruction_for_it_is_rejected_with_FF12()
    {
        var inward = await Arrives();
        var first = ReturnFor(inward);
        await SendBack(first, inward);
        await EndsAs(first, "accepted");
        var asked = Backend.Asked.Count;
        var second = ReturnFor(inward);

        var outcome = await SendBack(second, inward);

        await AssertRejectedByTheBank(second, outcome, "FF12");
        Assert.That((await InStore(second))!.Record.ReturnOfBooking, Is.EqualTo(inward.Credit.Text));
        Assert.That(Backend.Asked, Has.Count.EqualTo(asked));
    }

    // ---- (c) Asked for ----

    [Test]
    public async Task While_the_inward_payment_is_asked_for_another_instruction_for_it_is_told_to_try_again_and_is_not_recorded()
    {
        var inward = await Arrives();
        await SendBack(ReturnFor(inward), inward);
        var second = ReturnFor(inward);

        Assert.That(await SendBack(second, inward), Is.EqualTo(Later));

        Assert.That(await InStore(second), Is.Null);
        Assert.That(
            Log.Entries.Where(entry => entry.Level == LogLevel.Information && entry.Message.Contains(second.InstructionId, StringComparison.Ordinal)).Select(entry => entry.Message),
            Has.One.Contains(Customer));
    }

    [Test]
    public async Task After_the_backend_refused_a_debit_another_instruction_is_free_to_ask()
    {
        var inward = await Arrives();
        var (first, second) = (ReturnFor(inward), ReturnFor(inward));
        await SendBack(first, inward);
        await EndsAs(first, "rejected", "AM04");

        await SendBack(second, inward);

        Assert.That((await InStore(second))?.States.Single().State, Is.EqualTo("received"));
        Assert.That((await InStore(inward)).ReturnDebits.Select(row => row.State), Is.EquivalentTo(new[] { "refused", "asking" }));
    }

    [Test]
    public async Task Of_twenty_at_once_for_one_inward_payment_one_is_recorded()
    {
        var inward = await Arrives();
        var instructions = Enumerable.Range(0, 20).Select(_ => ReturnFor(inward)).ToList();

        var outcomes = await Task.WhenAll(instructions.Select(instruction => Task.Run(() => SendBack(instruction, inward))));

        Assert.That(outcomes, Is.All.EqualTo(Later));
        Assert.That(await InStore(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Of_twenty_at_once_of_one_instruction_one_writes_the_record()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => SendBack(instruction, inward))));

        Assert.That(outcomes, Is.All.EqualTo(Later));
        Assert.That(await InStore(), Has.Count.EqualTo(1));
    }

    // ---- With no backend, and the log ----

    [Test]
    public async Task With_no_backend_it_is_try_again_later_and_nothing_is_recorded()
    {
        var inward = await Arrives();
        await SendBack(ReturnFor(inward), inward);
        var returning = Returning(backend: null);

        Assert.That(await returning.Take(ReturnFor(inward), inward.Credit, CancellationToken.None), Is.EqualTo(Later));
        Assert.That(await returning.Take(ReturnFor(inward), null, CancellationToken.None), Is.EqualTo(Later));

        Assert.That(await InStore(), Has.Count.EqualTo(1), "the first alone, which had a backend");
    }

    [Test]
    public async Task One_entry_of_level_Information_says_what_was_recorded()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
        await SendBack(instruction, inward);
        await SendBack(instruction, inward);

        var id = (await TheOne()).Record.PaymentId;
        Assert.That(
            Log.Entries.Where(entry => entry.Level == LogLevel.Information && entry.Message.Contains(id, StringComparison.Ordinal)).Select(entry => entry.Message),
            Has.One.Contains(Customer).And.Contains(instruction.InstructionId).And.Contains(instruction.Account.Text).And.Contains(instruction.ReturnOf));
    }

    /// <summary>The record, the state rejected and the answer are there, written by the request, with no booking; and it was counted.</summary>
    private async Task AssertRejectedByTheBank(ReturnInstruction instruction, TakingOutcome outcome, string code, string? what = null)
    {
        var kept = await InStore(instruction);
        Assert.That(kept, Is.Not.Null, what);
        Assert.That(outcome, Is.EqualTo(Rejected(kept!.Record.PaymentId, code)), what);
        Assert.That(kept.Answers.Select(row => (row.Answer, row.RejectionReason, row.AnsweredBy, row.AnsweredAt)), Is.EqualTo(new[] { ("rejected", code, "request", Now) }), what);
        Assert.That((kept.States.Single().State, kept.Bookings.Count), Is.EqualTo(("rejected", 0)), what);
        Assert.That(Meter.Answered[^1], Is.EqualTo((1L, "rejected", "request")), what);
        Assert.That(Log.Entries[^1].Message, Does.Contain(kept.Record.PaymentId).And.Contain(code), what);
    }

    /// <summary>Writes the end of an instruction whose debit was asked for, as the module login.</summary>
    private async Task EndsAs(ReturnInstruction instruction, string answer, string? reason = null)
    {
        var kept = await InStore(instruction);
        Assert.That(kept, Is.Not.Null, "the instruction is recorded");
        await WriteAnswer(kept!.Record.PaymentId, answer, reason);
        await using var context = Contexts.Create();
        var debit = await context.ReturnDebits.SingleAsync(row => row.BookingReference == kept.Bookings.Single().BookingReference);
        debit.State = answer == "accepted" ? "booked" : "refused";
        await context.SaveChangesAsync();
    }

    /// <summary>The credit that sends a payment instruction back. The test itself marks the instruction sent.</summary>
    private async Task<string> CreditThatSendsBack(PaymentInstruction instruction)
    {
        var id = await PaymentIdOf(instruction);
        var window = await AskForWindow();
        await WriteAnswer(id, "accepted", null);
        await using var context = Contexts.Create();
        await context.States.Where(row => row.PaymentId == id).ExecuteUpdateAsync(set => set.SetProperty(row => row.State, "sent").SetProperty(row => row.WindowNumber, window));
        Assert.That(await Return(NewRequest(), id), Is.InstanceOf<MyBank.Payments.Clearing.ReturnOutcome.Recorded>());
        return (await InStore(instruction))!.Bookings.Single(row => row.Direction == "credit").BookingReference;
    }
}
