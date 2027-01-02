using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Tests.Support;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Payments.Tests;

/// <summary>CH6 R21 to R26, and R28, CH10 R11 and R12, and CH11 R15: an operator recalls an inward payment.</summary>
public sealed class RecallTests : GoingBackFixture
{
    private static readonly RecallOutcome Recalled = new RecallOutcome.Recalled();
    private static readonly RecallOutcome NotCovered = new RecallOutcome.NotCovered();
    private static readonly RecallOutcome LaterRecall = new RecallOutcome.TryAgainLater();
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    [Test]
    public async Task A_first_request_is_recorded_and_the_debit_is_booked_for_the_whole_amount()
    {
        var inward = await Arrives();
        var request = NewRequest();
        using var meter = new RecallMeter(Meter.Factory);

        Assert.That(await Recall(request, inward.Id), Is.EqualTo(Recalled));

        var kept = await InStore(inward);
        Assert.That((kept.Recall!.RequestId, kept.Recall.RequestedBy, kept.Recall.RequestedAt), Is.EqualTo((request.Text, Operator, Now)));
        var booking = kept.Bookings.Single(row => row.Direction == "debit");
        Assert.That((booking.PaymentId, booking.RecordedAt), Is.EqualTo(((string?)null, Now)));
        Assert.That(kept.ReturnDebits.Select(row => (row.BookingReference, row.State, row.Since)), Is.EqualTo(new[] { (booking.BookingReference, "booked", Now) }));
        Assert.That(Backend.Asked, Is.EqualTo(new[] { BookingRequest.Of(inward.Payment.Account, Direction.Debit, Nzd(250m), BookingReference.Of(booking.BookingReference)) }));
        Assert.That(meter.Counted, Is.EqualTo(new[] { (1L, "recalled") }));
        Assert.That(
            Log.Entries.Where(entry => entry.Level == LogLevel.Information && entry.Category.EndsWith("Recalling", StringComparison.Ordinal)).Select(entry => entry.Message),
            Is.EqualTo(new[] { $"Recorded the recall of the inward payment {inward.Id}, asked for by {Operator}.", $"The recall of the inward payment {inward.Id} is recalled, written by request." }));
    }

    [TestCase("JPY", "1050")]
    [TestCase("KWD", "1.234")]
    public async Task The_debit_is_for_the_amount_of_the_inward_payment_in_its_currency(string currency, string amount)
    {
        Assert.That(Money.TryRead(amount, Currency.FromCode(currency), out var money), Is.True);
        var inward = await Arrives(Inward() with { Amount = money! });

        await Recall(NewRequest(), inward.Id);

        Assert.That(Backend.Asked.Select(asked => asked.Amount), Is.EqualTo(new[] { money }));
    }

    [Test]
    public async Task It_is_recorded_before_the_backend_is_asked_and_no_transaction_is_open_then()
    {
        var inward = await Arrives();
        KeptInward? seen = null;
        int? locked = null;
        Backend.Before = async (_, _) =>
        {
            seen = await InStore(inward);

            // By the primary key: a read by the inward payment alone goes through every row, and meets the locks of other tests.
            locked = await Statements.ErrorOf(
                Store,
                "SELECT d.State FROM payments.ReturnDebit d WITH (XLOCK, NOWAIT) JOIN payments.Recall r WITH (XLOCK, NOWAIT) ON r.InwardPaymentId = d.InwardPaymentId "
                + $"WHERE d.BookingReference = N'{seen.ReturnDebits.Single().BookingReference}'");
        };

        await Recall(NewRequest(), inward.Id);

        Assert.That(seen?.Recall, Is.Not.Null, "the backend was asked, after the recall was recorded");
        Assert.That(seen!.ReturnDebits.Single().State, Is.EqualTo("asking"));
        Assert.That(locked, Is.Null, "no lock is held on the rows");
    }

    [Test]
    public async Task The_same_again_gets_the_same_outcome_and_the_backend_is_asked_once()
    {
        var (inward, other) = (await Arrives(), await Arrives());
        var request = NewRequest();
        Assert.That(await Recall(request, inward.Id), Is.EqualTo(Recalled));

        Assert.That(await Recall(request, inward.Id), Is.EqualTo(Recalled));
        Assert.That(await Recall(request, other.Id), Is.EqualTo(new RecallOutcome.RequestIdReused()));

        Assert.That(Backend.Asked, Has.Count.EqualTo(1));
        Assert.That((await InStore(other)).Recall, Is.Null);
        Assert.That(Log.Entries.Count(entry => entry.Level == LogLevel.Warning), Is.EqualTo(1));
    }

    [Test]
    public async Task What_the_account_does_not_cover_is_not_recalled_for_good()
    {
        var inward = await Arrives();
        var request = NewRequest();
        using var meter = new RecallMeter(Meter.Factory);
        Backend.Answer = Refused;
        Assert.That(await Recall(request, inward.Id), Is.EqualTo(NotCovered));
        var debit = (await InStore(inward)).ReturnDebits.Single();
        Assert.That((debit.State, debit.RefusalReason), Is.EqualTo(("refused", "insufficientFunds")));
        Backend.Answer = Booked;

        Assert.That(await Recall(request, inward.Id), Is.EqualTo(NotCovered));
        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(new RecallOutcome.AlreadyRecalled("refused")));

        Assert.That(Backend.Asked, Has.Count.EqualTo(1));
        Assert.That(meter.Counted, Is.EqualTo(new[] { (1L, "notCovered") }));
    }

    [TestCaseSource(nameof(TheFourReasons))]
    public async Task What_the_backend_refuses_for_another_reason_is_refused_with_the_reason_for_good(RefusalReason reason, string word, string code)
    {
        var inward = await Arrives();
        var request = NewRequest();
        using var meter = new RecallMeter(Meter.Factory);
        Backend.Answer = new BookingAnswer.Refused(reason);

        Assert.That(await Recall(request, inward.Id), Is.EqualTo(new RecallOutcome.Refused(word)));

        var debit = (await InStore(inward)).ReturnDebits.Single();
        Assert.That((debit.State, debit.RefusalReason), Is.EqualTo(("refused", word)));
        Backend.Answer = Booked;
        Assert.That(await Recall(request, inward.Id), Is.EqualTo(new RecallOutcome.Refused(word)));
        Assert.That(Backend.Asked, Has.Count.EqualTo(1));
        Assert.That(meter.Counted, Is.EqualTo(new[] { (1L, "refused") }));
        Assert.That(
            Log.Entries.Where(entry => entry.Level == LogLevel.Information).Select(entry => entry.Message),
            Has.One.EqualTo($"The recall of the inward payment {inward.Id} is refused with {word}, written by request."));

        // The inward payment is free: the customer may still send it back.
        var instruction = ReturnFor(inward);
        Assert.That(await SendBack(instruction, inward), Is.EqualTo(Accepted(await PaymentIdOf(instruction))));
    }

    [Test]
    public async Task A_return_debit_that_was_refused_before_there_were_reasons_was_not_covered()
    {
        var inward = await Arrives();
        var request = NewRequest();
        Backend.Answer = OutOfReach;
        Assert.That(await Recall(request, inward.Id), Is.EqualTo(LaterRecall));
        Assert.That(await Statements.ErrorOf(Store, $"UPDATE payments.ReturnDebit SET State = N'refused' WHERE InwardPaymentId = N'{inward.Id}'"), Is.Null);
        Backend.Answer = Booked;

        Assert.That(await Recall(request, inward.Id), Is.EqualTo(NotCovered));

        Assert.That(Backend.Asked, Has.Count.EqualTo(1));
    }

    // ---- CH11 R15: the write that ends a return debit ----

    [Test]
    public async Task A_recall_whose_return_debit_has_ended_by_another_hand_writes_nothing_and_is_told_to_try_again()
    {
        var inward = await Arrives();
        var request = NewRequest();
        using var meter = new RecallMeter(Meter.Factory);
        Backend.Before = async (asked, _) => Assert.That(
            await Statements.ErrorOf(Store, $"UPDATE payments.ReturnDebit SET State = N'refused', RefusalReason = N'accountBlocked' WHERE BookingReference = N'{asked.Reference.Text}'"),
            Is.Null);

        RecallOutcome? outcome = null;
        Assert.That(async () => outcome = await Recall(request, inward.Id), Throws.Nothing);

        Assert.That(outcome, Is.EqualTo(LaterRecall));
        var debit = (await InStore(inward)).ReturnDebits.Single();
        Assert.That((debit.State, debit.RefusalReason), Is.EqualTo(("refused", "accountBlocked")), "as the other wrote it");
        Assert.That(Log.Entries.Where(entry => entry.Level == LogLevel.Error).Select(entry => entry.Message), Has.One.Items.And.One.Contains(debit.BookingReference));
        Assert.That(meter.Counted, Is.Empty);
        Backend.Before = null;
        Assert.That(await Recall(request, inward.Id), Is.EqualTo(new RecallOutcome.Refused("accountBlocked")));
        Assert.That(Backend.Asked, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Of_twenty_writers_that_end_one_return_debit_at_once_one_changes_it()
    {
        var inward = await Arrives();
        Backend.Answer = OutOfReach;
        await Recall(NewRequest(), inward.Id);
        var reference = (await InStore(inward)).ReturnDebits.Single().BookingReference;

        bool[] changed = [];
        Assert.That(async () => changed = await Task.WhenAll(Enumerable.Range(0, 20).Select(writer => Task.Run(() => End(writer)))), Throws.Nothing);

        Assert.That(changed.Count(did => did), Is.EqualTo(1));
        var one = Array.IndexOf(changed, true);
        var debit = (await InStore(inward)).ReturnDebits.Single();
        Assert.That((debit.State, debit.RefusalReason, debit.Since), Is.EqualTo((one % 2 == 0 ? "booked" : "refused", one % 2 == 0 ? null : "accountClosed", Now.AddMinutes(one))));

        async Task<bool> End(int writer)
        {
            var ended = await Contexts.Run(
                async (context, token) =>
                {
                    var did = await context.EndReturnDebit(reference, writer % 2 == 0 ? null : RefusalReason.AccountClosed, Now.AddMinutes(writer), token);
                    await context.SaveChangesAsync(token);
                    return did;
                },
                CancellationToken.None);
            return ((UseCaseOutcome<bool>.Done)ended).Value;
        }
    }

    // ---- The noes ----

    [Test]
    public async Task An_id_that_no_inward_payment_has_is_unknown()
    {
        using var meter = new RecallMeter(Meter.Factory);

        Assert.That(await Recall(NewRequest(), new string('0', 32)), Is.EqualTo(new RecallOutcome.UnknownInwardPayment()));

        Assert.That((meter.Counted.Count, Backend.Asked.Count), Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task An_inward_payment_whose_credit_waits_has_not_arrived()
    {
        var inward = await Injected();

        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(new RecallOutcome.NotArrived("waiting")));

        Assert.That((await InStore(inward)).Recall, Is.Null);
    }

    [Test]
    public async Task What_the_customer_sent_back_is_already_returned()
    {
        var inward = await Arrives();
        await SendBack(ReturnFor(inward), inward);

        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(new RecallOutcome.AlreadyReturned()));

        Assert.That((await InStore(inward)).Recall, Is.Null);
    }

    [Test]
    public async Task An_inward_payment_is_recalled_once()
    {
        var inward = await Arrives();
        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(Recalled));

        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(new RecallOutcome.AlreadyRecalled("booked")));
    }

    [Test]
    public async Task Of_twenty_requests_at_once_one_recalls_and_the_others_are_answered_already_recalled()
    {
        var inward = await Arrives();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Recall(NewRequest(), inward.Id))));

        Assert.That(outcomes.Count(outcome => outcome == Recalled), Is.EqualTo(1));
        Assert.That(outcomes.Count(outcome => outcome is RecallOutcome.AlreadyRecalled { State: "asking" or "booked" }), Is.EqualTo(19));
        Assert.That(Backend.Asked, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_recall_that_another_request_makes_between_two_reads_is_already_recalled([Range(1, 5)] int beforeTheStatement)
    {
        var inward = await Arrives();
        var other = new BeforeAStatement(beforeTheStatement, async () => Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(Recalled)));
        var recalling = new Recalling(other.Contexts(Store), Backend, Gate, Time, Meter.Factory, Logger<Recalling>());

        var outcome = await recalling.Recall(NewRequest(), inward.Id, Operator, CancellationToken.None);

        Assert.That(other.Happened, Is.True);
        Assert.That(outcome, Is.EqualTo(new RecallOutcome.AlreadyRecalled("booked")));
        Assert.That(Backend.Asked, Has.Count.EqualTo(1));
    }

    // ---- A recall and a return instruction ----

    [Test]
    public async Task After_a_recall_a_return_instruction_is_rejected_with_FF12()
    {
        var inward = await Arrives();
        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(Recalled));
        var instruction = ReturnFor(inward);

        Assert.That(await SendBack(instruction, inward), Is.EqualTo(Rejected(await PaymentIdOf(instruction), "FF12")));
    }

    [Test]
    public async Task After_a_recall_that_was_not_covered_the_customer_may_still_send_the_payment_back()
    {
        var inward = await Arrives();
        Backend.Answer = Refused;
        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(NotCovered));
        Backend.Answer = Booked;
        var instruction = ReturnFor(inward);

        Assert.That(await SendBack(instruction, inward), Is.EqualTo(Accepted(await PaymentIdOf(instruction))));
    }

    [Test]
    public async Task After_a_return_instruction_that_was_not_covered_the_payment_may_be_recalled()
    {
        var inward = await Arrives();
        Backend.Answer = Refused;
        await SendBack(ReturnFor(inward), inward);
        Backend.Answer = Booked;

        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(Recalled));
    }

    [Test]
    public async Task While_a_return_instruction_is_at_work_the_recall_is_told_to_try_again_and_is_not_recorded()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
        Backend.Answer = OutOfReach;
        await SendBack(instruction, inward);
        var request = NewRequest();

        Assert.That(await Recall(request, inward.Id), Is.EqualTo(LaterRecall));
        Assert.That((await InStore(inward)).Recall, Is.Null);
        Backend.Answer = Booked;
        await SendBack(instruction, inward);

        Assert.That(await Recall(request, inward.Id), Is.EqualTo(new RecallOutcome.AlreadyReturned()));
    }

    // ---- Try again later, and the lock ----

    [Test]
    public async Task With_no_answer_of_the_backend_the_recall_is_recorded_and_the_next_goes_on_from_it()
    {
        var inward = await Arrives();
        var request = NewRequest();
        Backend.Answer = OutOfReach;

        Assert.That(await Recall(request, inward.Id), Is.EqualTo(LaterRecall));

        var kept = await InStore(inward);
        Assert.That(kept.Recall, Is.Not.Null);
        Assert.That(kept.ReturnDebits.Single().State, Is.EqualTo("asking"));
        Assert.That(Log.Entries.Where(entry => entry.Level == LogLevel.Warning).Select(entry => entry.Message), Has.One.Contains(inward.Id).And.Contains("out of reach"));
        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(new RecallOutcome.AlreadyRecalled("asking")));
        Backend.Answer = Booked;
        Assert.That(await Recall(request, inward.Id), Is.EqualTo(Recalled));
        Assert.That(Backend.Asked.Select(asked => asked.Reference).Distinct(), Has.One.Items);
    }

    [Test]
    public async Task With_no_backend_it_is_try_again_later_and_nothing_is_recorded()
    {
        var inward = await Arrives();

        Assert.That(await Recalling(backend: null).Recall(NewRequest(), inward.Id, Operator, CancellationToken.None), Is.EqualTo(LaterRecall));
        Assert.That(await Recalling(backend: null).Recall(NewRequest(), new string('0', 32), Operator, CancellationToken.None), Is.EqualTo(LaterRecall), "nothing is read");

        Assert.That((await InStore(inward)).Recall, Is.Null);
    }

    [Test]
    public async Task While_another_has_the_recall_lock_a_repeat_is_told_to_try_again_at_once()
    {
        var inward = await Arrives();
        var request = NewRequest();
        Backend.Answer = OutOfReach;
        await Recall(request, inward.Id);
        Backend.Answer = Booked;
        await using var connection = new SqlConnection(Store);
        await connection.OpenAsync();
        await using (var held = await SessionLock.TryTake(connection, MyBank.Payments.Clearing.Recalling.LockName(inward.Id), CancellationToken.None))
        {
            Assert.That(held, Is.Not.Null);
            Assert.That(await Recall(request, inward.Id).WaitAsync(Patience), Is.EqualTo(LaterRecall));
            Assert.That(Backend.Asked, Has.Count.EqualTo(1));
        }

        Assert.That(await Recall(request, inward.Id), Is.EqualTo(Recalled));
    }

    [Test]
    public async Task The_recall_lock_ends_with_the_connection()
    {
        var inward = await Arrives();
        var request = NewRequest();
        var inside = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Backend.Before = async (_, token) =>
        {
            inside.TrySetResult();
            await go.Task.WaitAsync(Patience, token);
        };
        var first = Recall(request, inward.Id);
        Assert.That(await Task.WhenAny(inside.Task, first), Is.SameAs(inside.Task), "the first call is inside the backend");

        await EndTheSessionThatHolds(MyBank.Payments.Clearing.Recalling.LockName(inward.Id));
        Backend.Before = null;
        Assert.That(await Recall(request, inward.Id), Is.EqualTo(Recalled));
        go.SetResult();

        // What the first call then ends with is not the point, as long as it is no other outcome.
        try
        {
            Assert.That(await first, Is.EqualTo(Recalled));
        }
        catch (Exception error) when (error is not AssertionException)
        {
        }

        Assert.That(Backend.Held, Has.Count.EqualTo(1));
    }

    // ---- R26: a stop after each step ----

    [Test]
    public async Task Stopped_before_the_record_is_committed_the_store_holds_no_recall_and_a_request_is_a_first_one()
    {
        var inward = await Arrives();
        var request = NewRequest();
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        Assert.That(async () => await Recall(request, inward.Id, stop.Token), Throws.InstanceOf<OperationCanceledException>());

        Assert.That((await InStore(inward)).Recall, Is.Null);
        Assert.That(await Recall(request, inward.Id), Is.EqualTo(Recalled));
    }

    [TestCase("before the backend is asked", 0)]
    [TestCase("after the backend booked, and its answer was lost", 1)]
    [TestCase("after the backend answered booked", 1)]
    [TestCase("after the backend answered refused", 0)]
    public async Task Stopped_the_inward_payment_stays_asked_for_and_the_next_asks_for_the_same_booking(string where, int held)
    {
        var inward = await Arrives();
        var request = NewRequest();
        using var stop = new CancellationTokenSource();
        switch (where)
        {
            case "before the backend is asked":
                Backend.Before = (_, _) => throw new InvalidOperationException("The test ends the work here.");
                break;
            case "after the backend booked, and its answer was lost":
                Backend.After = (_, _) => throw new InvalidOperationException("The test ends the work here.");
                break;
            default:
                Backend.Answer = held == 1 ? Booked : Refused;
                Backend.After = (_, _) => stop.CancelAsync();
                break;
        }

        Assert.That(async () => await Recall(request, inward.Id, stop.Token), Throws.Exception);

        var kept = await InStore(inward);
        Assert.That((kept.Recall?.RequestId, kept.ReturnDebits.Single().State, Backend.Held.Count), Is.EqualTo((request.Text, "asking", held)));
        (Backend.Before, Backend.After, Backend.Answer) = (null, null, Booked);
        Assert.That(await SendBack(ReturnFor(inward), inward), Is.EqualTo(Later), "a return instruction for the inward payment");
        Assert.That(await Recall(request, inward.Id), Is.EqualTo(Recalled));
        Assert.That(Backend.Asked.Select(asked => asked.Reference.Text).Distinct(), Is.EqualTo(new[] { kept.ReturnDebits.Single().BookingReference }));
        Assert.That(Backend.Held, Has.Count.EqualTo(1));
    }
}
