using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Payments.Tests.Support;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Payments.Tests;

/// <summary>CH6 R14 to R17, and R20 for the answer, CH10 R11, and CH11 R15: the debit of a return instruction, its answer, and a stop after each step.</summary>
public sealed class ReturnAnsweringTests : GoingBackFixture
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    // ---- The debit and the answer ----

    [Test]
    public async Task A_return_instruction_is_booked_for_the_whole_amount_and_accepted()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);

        var outcome = await SendBack(instruction, inward);

        var kept = await TheOne();
        Assert.That(outcome, Is.EqualTo(Accepted(kept.Record.PaymentId)));
        Assert.That(
            Backend.Asked,
            Is.EqualTo(new[] { BookingRequest.Of(inward.Payment.Account, Direction.Debit, Nzd(250m), BookingReference.Of(kept.Bookings.Single().BookingReference)) }));
        Assert.That(kept.Answers.Select(row => (row.Answer, row.RejectionReason, row.AnsweredAt, row.AnsweredBy)), Is.EqualTo(new[] { ("accepted", (string?)null, Now, "request") }));
        Assert.That((kept.States.Single().State, kept.ReturnDebits.Single().State), Is.EqualTo(("accepted", "booked")));
        Assert.That(Meter.Answered, Is.EqualTo(new[] { (1L, "accepted", "request") }));
        Assert.That(Log.Entries.Select(entry => entry.Message), Has.One.EqualTo($"The payment {kept.Record.PaymentId} is accepted, written by request."));
    }

    [TestCase("JPY", "1050")]
    [TestCase("KWD", "1.234")]
    public async Task The_debit_is_for_the_amount_of_the_inward_payment_in_its_currency(string currency, string amount)
    {
        Assert.That(Money.TryRead(amount, Currency.FromCode(currency), out var money), Is.True);
        var inward = await Arrives(Inward() with { Amount = money! });

        await SendBack(ReturnFor(inward), inward);

        Assert.That(Backend.Asked.Select(asked => asked.Amount), Is.EqualTo(new[] { money }));
    }

    [Test]
    public async Task It_is_recorded_before_the_backend_is_asked_and_no_transaction_is_open_then()
    {
        var inward = await Arrives();
        Kept? seen = null;
        int? locked = null;
        Backend.Before = async (_, _) =>
        {
            seen = await TheOne();
            locked = await Statements.ErrorOf(
                Store,
                "SELECT s.State FROM payments.PaymentState s WITH (XLOCK, NOWAIT) JOIN payments.PaymentInstruction i WITH (XLOCK, NOWAIT) ON i.PaymentId = s.PaymentId "
                + "JOIN payments.Booking b WITH (XLOCK, NOWAIT) ON b.PaymentId = s.PaymentId JOIN payments.ReturnDebit d WITH (XLOCK, NOWAIT) ON d.BookingReference = b.BookingReference "
                + $"WHERE s.PaymentId = N'{seen.Record.PaymentId}'");
        };

        await SendBack(ReturnFor(inward), inward);

        Assert.That(seen, Is.Not.Null, "the backend was asked");
        Assert.That((seen!.States.Single().State, seen.Answers.Count, seen.ReturnDebits.Single().State), Is.EqualTo(("received", 0, "asking")));
        Assert.That(Backend.Asked.Single().Reference.Text, Is.EqualTo(seen.Bookings.Single().BookingReference));
        Assert.That(locked, Is.Null, "no lock is held on the rows");
    }

    [Test]
    public async Task The_same_again_is_given_the_same_answer_and_the_backend_is_asked_once()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
        var first = await SendBack(instruction, inward);

        Assert.That((await SendBack(instruction, inward), await SendBack(instruction, found: null)), Is.EqualTo((first, first)));

        Assert.That(first, Is.InstanceOf<TakingOutcome.Answered>());
        Assert.That(Backend.Asked, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_refusal_is_a_rejection_with_AM04_that_stands_and_leaves_the_inward_payment_free()
    {
        var inward = await Arrives();
        var (first, second) = (ReturnFor(inward), ReturnFor(inward));
        Backend.Answer = Refused;
        var rejected = await SendBack(first, inward);
        var kept = await InStore(first);
        Assert.That(rejected, Is.EqualTo(Rejected(kept!.Record.PaymentId, "AM04")));
        Assert.That((kept.States.Single().State, kept.ReturnDebits.Single().State), Is.EqualTo(("rejected", "refused")));
        Assert.That(kept.ReturnDebits.Single().RefusalReason, Is.EqualTo("insufficientFunds"));
        Backend.Answer = Booked;

        Assert.That(await SendBack(first, inward), Is.EqualTo(rejected));
        Assert.That(Backend.Asked, Has.Count.EqualTo(1), "a rejection stands, whatever the backend would do now");
        Assert.That(await SendBack(second, inward), Is.EqualTo(Accepted(await PaymentIdOf(second))));

        Assert.That((await InStore(inward)).ReturnDebits.Select(row => row.State), Is.EquivalentTo(new[] { "refused", "booked" }));
    }

    [TestCaseSource(nameof(TheFourReasons))]
    public async Task A_refusal_for_another_reason_is_kept_with_the_return_debit_and_leaves_the_inward_payment_free(RefusalReason reason, string word, string code)
    {
        var inward = await Arrives();
        var (first, second) = (ReturnFor(inward), ReturnFor(inward));
        Backend.Answer = new BookingAnswer.Refused(reason);

        Assert.That(await SendBack(first, inward), Is.EqualTo(Rejected(await PaymentIdOf(first), code)));

        var kept = (await InStore(first))!.ReturnDebits.Single();
        Assert.That((kept.State, kept.RefusalReason), Is.EqualTo(("refused", word)));
        Backend.Answer = Booked;
        Assert.That(await SendBack(second, inward), Is.EqualTo(Accepted(await PaymentIdOf(second))));
        Assert.That((await InStore(second))!.ReturnDebits.Select(row => (row.State, row.RefusalReason)), Is.EqualTo(new[] { ("booked", (string?)null) }));
    }

    [Test]
    public async Task Once_it_went_back_another_instruction_is_rejected_with_FF12()
    {
        var inward = await Arrives();
        await SendBack(ReturnFor(inward), inward);
        var second = ReturnFor(inward);

        Assert.That(await SendBack(second, inward), Is.EqualTo(Rejected(await PaymentIdOf(second), "FF12")));
        Assert.That(Backend.Asked, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Try_again_later_writes_nothing_and_the_next_call_asks_for_the_same_booking()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
        Backend.Answer = OutOfReach;

        Assert.That(await SendBack(instruction, inward), Is.EqualTo(Later));

        var kept = await TheOne();
        Assert.That((kept.Answers.Count, kept.States.Single().State, kept.ReturnDebits.Single().State), Is.EqualTo((0, "received", "asking")));
        Assert.That(Log.Entries.Where(entry => entry.Level == LogLevel.Warning).Select(entry => entry.Message), Has.One.Contains(kept.Record.PaymentId).And.Contains("out of reach"));

        Backend.Answer = Booked;
        Assert.That(await SendBack(instruction, inward), Is.EqualTo(Accepted(kept.Record.PaymentId)));
        Assert.That(Backend.Asked.Select(asked => asked.Reference).ToList(), Has.Count.EqualTo(2).And.All.EqualTo(Backend.Asked[0].Reference));
    }

    [Test]
    public async Task When_the_return_debit_cannot_be_written_no_answer_is_written()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
        await using var connection = new SqlConnection(Store);
        await connection.OpenAsync();
        SqlTransaction? transaction = null;
        Backend.After = async (asked, _) =>
        {
            transaction = (SqlTransaction)await connection.BeginTransactionAsync();
            await using var hold = new SqlCommand($"UPDATE payments.ReturnDebit SET Since = Since WHERE BookingReference = N'{asked.Reference.Text}'", connection, transaction);
            await hold.ExecuteNonQueryAsync();
        };
        var contexts = new ModuleContexts<PaymentsDbContext>(Store, options => new PaymentsDbContext(options), TimeSpan.FromMilliseconds(100));
        var returning = new ReturnTaking(contexts, new Answering(contexts, Backend, Time, Meter.Factory, Logger<Answering>()), Gate, Time, Logger<ReturnTaking>());

        Assert.That(await returning.Take(instruction, inward.Credit, CancellationToken.None), Is.EqualTo(Later));

        Assert.That(transaction, Is.Not.Null, "the backend was asked");
        var kept = await TheOne();
        Assert.That((kept.Answers.Count, kept.States.Single().State), Is.EqualTo((0, "received")));
        Backend.After = null;
        await transaction!.DisposeAsync();
        Assert.That(await SendBack(instruction, inward), Is.EqualTo(Accepted(kept.Record.PaymentId)));
    }

    /// <summary>CH11 R15.</summary>
    [Test]
    public async Task When_the_return_debit_has_ended_by_another_hand_no_answer_is_written()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
        Backend.Before = async (asked, _) => Assert.That(await SetReturnDebit(asked.Reference.Text, "booked"), Is.Null);
        Backend.Answer = Refused;

        TakingOutcome? outcome = null;
        Assert.That(async () => outcome = await SendBack(instruction, inward), Throws.Nothing);

        Assert.That(outcome, Is.EqualTo(Later));
        var kept = await TheOne();
        Assert.That((kept.Answers.Count, kept.States.Single().State, kept.ReturnDebits.Single().State), Is.EqualTo((0, "received", "booked")));
        Assert.That(Log.Entries.Where(entry => entry.Level == LogLevel.Error).Select(entry => entry.Message), Has.One.Items.And.One.Contains(kept.Bookings.Single().BookingReference));
        Assert.That(Meter.Answered, Is.Empty);

        // The store is put right: no code of the module leaves a received instruction with a return debit that is booked.
        Assert.That(await SetReturnDebit(kept.Bookings.Single().BookingReference, "asking"), Is.Null);

        Task<int?> SetReturnDebit(string reference, string state) =>
            Statements.ErrorOf(Store, $"UPDATE payments.ReturnDebit SET State = N'{state}' WHERE BookingReference = N'{reference}'");
    }

    // ---- Many at once ----

    [Test]
    public async Task While_one_is_inside_the_backend_another_for_the_inward_payment_is_told_to_try_again_and_then_that_it_went_back()
    {
        var inward = await Arrives();
        var (first, second) = (ReturnFor(inward), ReturnFor(inward));
        var inside = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Backend.Before = async (_, token) =>
        {
            inside.TrySetResult();
            await go.Task.WaitAsync(Patience, token);
        };

        var working = SendBack(first, inward);
        Assert.That(await Task.WhenAny(inside.Task, working), Is.SameAs(inside.Task), "the first call is inside the backend");
        var meanwhile = await SendBack(second, inward).WaitAsync(Patience);
        var recorded = await InStore(second);
        go.SetResult();

        Assert.That((meanwhile, recorded), Is.EqualTo((Later, (Kept?)null)));
        Assert.That(await working, Is.EqualTo(Accepted(await PaymentIdOf(first))));
        Assert.That(await SendBack(second, inward), Is.EqualTo(Rejected(await PaymentIdOf(second), "FF12")));
    }

    [Test]
    public async Task Of_twenty_instructions_at_once_one_sends_the_inward_payment_back()
    {
        var inward = await Arrives();
        var instructions = Enumerable.Range(0, 20).Select(_ => ReturnFor(inward)).ToList();

        var outcomes = await Task.WhenAll(instructions.Select(instruction => Task.Run(() => SendBack(instruction, inward))));

        Assert.That(outcomes.Select(Word), Has.One.EqualTo("accepted").And.All.AnyOf("accepted", "FF12", "later"));
        Assert.That(Backend.Asked.Select(asked => asked.Reference).Distinct(), Has.One.Items);
        Assert.That(await InStore(), Has.Count.EqualTo(outcomes.Count(outcome => Word(outcome) != "later")), "one that is to try again is not recorded");
        var again = await Task.WhenAll(instructions.Select(instruction => Task.Run(() => SendBack(instruction, inward))));
        Assert.That((again.Count(outcome => Word(outcome) == "accepted"), again.Count(outcome => Word(outcome) == "FF12")), Is.EqualTo((1, 19)));
    }

    /// <summary>Each refusal frees the inward payment for the next, so the key of a return debit is lost again and again.</summary>
    [Test]
    public async Task Of_twenty_at_once_with_a_backend_that_refuses_none_fails()
    {
        var inward = await Arrives();
        Backend.Answer = Refused;

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => SendBack(ReturnFor(inward), inward))));

        Assert.That(outcomes.Select(Word), Has.Some.EqualTo("AM04").And.All.AnyOf("AM04", "later"));
    }

    // ---- R17: a stop after each step ----

    [Test]
    public async Task Stopped_before_the_record_is_committed_the_store_holds_nothing_and_a_request_is_a_first_one()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        Assert.That(async () => await Returning().Take(instruction, inward.Credit, stop.Token), Throws.InstanceOf<OperationCanceledException>());

        Assert.That(await InStore(), Is.Empty);
        Assert.That(await SendBack(instruction, inward), Is.EqualTo(Accepted(await PaymentIdOf(instruction))));
    }

    [TestCase("before the backend is asked", 0)]
    [TestCase("after the backend booked, and its answer was lost", 1)]
    [TestCase("after the backend answered booked", 1)]
    [TestCase("after the backend answered refused", 0)]
    public async Task Stopped_the_inward_payment_stays_asked_for_and_the_next_asks_for_the_same_booking(string where, int held)
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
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

        Assert.That(async () => await Returning().Take(instruction, inward.Credit, stop.Token), Throws.Exception);

        var kept = await TheOne();
        Assert.That((kept.Answers.Count, kept.States.Single().State, kept.ReturnDebits.Single().State, Backend.Held.Count), Is.EqualTo((0, "received", "asking", held)));
        (Backend.Before, Backend.After, Backend.Answer) = (null, null, Booked);
        Assert.That(await SendBack(ReturnFor(inward), inward), Is.EqualTo(Later), "another for the inward payment");
        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(new Clearing.RecallOutcome.TryAgainLater()), "a recall of the inward payment");
        Assert.That(await SendBack(instruction, inward), Is.EqualTo(Accepted(kept.Record.PaymentId)));
        Assert.That(Backend.Asked.Select(asked => asked.Reference.Text).Distinct(), Is.EqualTo(new[] { kept.Bookings.Single().BookingReference }));
        Assert.That(Backend.Held, Has.Count.EqualTo(1));
    }

    private static string Word(TakingOutcome outcome) => outcome switch
    {
        TakingOutcome.Answered { Answer: PaymentAnswer.Accepted } => "accepted",
        TakingOutcome.Answered { Answer: PaymentAnswer.Rejected rejected } => rejected.Reason,
        TakingOutcome.TryAgainLater => "later",
        _ => outcome.ToString(),
    };
}
