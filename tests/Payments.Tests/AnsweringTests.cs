using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;
using MyBank.Testing;

namespace MyBank.Payments.Tests;

/// <summary>CH4 R20 to R22, and R25 for the answer: the lock, the answer, and a stop after each step.</summary>
public sealed class AnsweringTests : PaymentsFixture
{
    private static readonly TakingOutcome Later = new TakingOutcome.TryAgainLater();
    private static readonly PaymentAnswer Accepted = new PaymentAnswer.Accepted();
    private static readonly PaymentAnswer LackOfMoney = new PaymentAnswer.Rejected("AM04");
    private static readonly BookingAnswer Refused = new BookingAnswer.Refused(RefusalReason.InsufficientFunds);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private static PaymentAnswer? AnswerOf(TakingOutcome outcome) => (outcome as TakingOutcome.Answered)?.Answer;

    // ---- R17 to R19, now with an answer ----

    [Test]
    public async Task A_first_instruction_is_booked_and_accepted()
    {
        var instruction = Instruction();

        var outcome = await Take(instruction);

        var kept = await TheOne();
        Assert.That(outcome, Is.EqualTo(new TakingOutcome.Answered(kept.Record.PaymentId, Accepted)));
        Assert.That(
            Backend.Asked,
            Is.EqualTo(new[] { BookingRequest.Of(instruction.Account, Direction.Debit, Nzd(600m), BookingReference.Of(kept.Bookings.Single().BookingReference)) }));
        var answer = kept.Answers.Single();
        Assert.That((answer.Answer, answer.RejectionReason, answer.AnsweredAt, answer.AnsweredBy), Is.EqualTo(("accepted", (string?)null, Now, "request")));
        Assert.That(kept.States.Single().State, Is.EqualTo("accepted"));
    }

    [Test]
    public async Task It_is_recorded_before_the_backend_is_asked_and_no_transaction_is_open_then()
    {
        Kept? seen = null;
        int? locked = null;
        Backend.Before = async (_, _) =>
        {
            seen = await TheOne();
            locked = await Statements.ErrorOf(
                Store,
                $"SELECT s.State FROM payments.PaymentState s WITH (XLOCK, NOWAIT) JOIN payments.PaymentInstruction i WITH (XLOCK, NOWAIT) ON i.PaymentId = s.PaymentId WHERE s.PaymentId = N'{seen.Record.PaymentId}'");
        };

        await Take(Instruction());

        Assert.That(seen, Is.Not.Null);
        Assert.That((seen!.States.Single().State, seen.Answers.Count), Is.EqualTo(("received", 0)));
        Assert.That(Backend.Asked.Single().Reference.Text, Is.EqualTo(seen.Bookings.Single().BookingReference));
        Assert.That(locked, Is.Null, "no lock is held on the rows");
    }

    [Test]
    public async Task The_same_again_is_given_the_same_answer_and_the_backend_is_asked_once()
    {
        var instruction = Instruction();
        var first = await Take(instruction);

        Assert.That(await Take(instruction), Is.EqualTo(first));

        Assert.That(AnswerOf(first), Is.EqualTo(Accepted));
        Assert.That(Backend.Asked, Has.Count.EqualTo(1));
        Assert.That((await TheOne()).Answers, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task After_a_rejection_the_same_is_rejected_again_whatever_the_backend_would_do_now()
    {
        var instruction = Instruction();
        Backend.Answer = Refused;
        var first = await Take(instruction);
        Backend.Answer = new BookingAnswer.Booked();

        Assert.That(await Take(instruction), Is.EqualTo(first));

        Assert.That(AnswerOf(first), Is.EqualTo(LackOfMoney));
        Assert.That(Backend.Asked, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Of_twenty_at_once_the_backend_is_asked_for_one_booking_and_each_is_given_the_one_answer_or_none()
    {
        var instruction = Instruction();
        Backend.Before = (_, token) => Task.Delay(50, token);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Take(instruction))));

        var kept = await TheOne();
        TakingOutcome answered = new TakingOutcome.Answered(kept.Record.PaymentId, Accepted);
        Assert.That(outcomes, Has.All.EqualTo(answered).Or.EqualTo(Later));
        Assert.That(outcomes, Has.Member(answered));
        Assert.That(Backend.Asked.Select(asked => asked.Reference).Distinct(), Has.One.Items);

        var again = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Take(instruction))));
        Assert.That(again, Is.All.EqualTo(answered));
        Assert.That(Backend.Held, Has.Count.EqualTo(1));
    }

    // ---- R20: the lock ----

    [Test]
    public async Task While_one_is_at_work_on_an_instruction_another_gives_try_again_later_at_once()
    {
        var instruction = Instruction();
        var (inside, go) = WaitInside(instruction);

        var first = Take(instruction);
        Assert.That(await Task.WhenAny(inside, first), Is.SameAs(inside), "the first call is inside the backend");
        var second = await Take(instruction).WaitAsync(Patience);
        var other = await Take(Instruction()).WaitAsync(Patience);
        Assert.That(first.IsCompleted, Is.False);
        go();

        Assert.That(second, Is.EqualTo(Later));
        Assert.That((AnswerOf(other), AnswerOf(await first)), Is.EqualTo((Accepted, Accepted)));
        Assert.That(Backend.Asked.Count(asked => asked.Account == instruction.Account), Is.EqualTo(1));
    }

    [Test]
    public async Task The_lock_ends_with_the_connection()
    {
        var instruction = Instruction();
        var (inside, go) = WaitInside(instruction);
        var first = Take(instruction);
        Assert.That(await Task.WhenAny(inside, first), Is.SameAs(inside), "the first call is inside the backend");

        await EndTheSessionThatHolds(Answering.LockName((await TheOne()).Record.PaymentId));
        Backend.Before = null;
        Assert.That(AnswerOf(await Take(instruction)), Is.EqualTo(Accepted));
        go();

        // What the first call then ends with is not the point, as long as it is no other answer.
        try
        {
            Assert.That(AnswerOf(await first), Is.EqualTo(Accepted));
        }
        catch (Exception error) when (error is not AssertionException)
        {
        }

        Assert.That((await TheOne()).Answers, Has.Count.EqualTo(1));
        Assert.That(Backend.Held, Has.Count.EqualTo(1));
    }

    // ---- R21: the answer ----

    [Test]
    public async Task A_refusal_of_the_backend_is_a_rejection_with_the_code_AM04()
    {
        Backend.Answer = Refused;

        Assert.That(AnswerOf(await Take(Instruction())), Is.EqualTo(LackOfMoney));

        var kept = await TheOne();
        var answer = kept.Answers.Single();
        Assert.That((answer.Answer, answer.RejectionReason, answer.AnsweredBy, kept.States.Single().State), Is.EqualTo(("rejected", "AM04", "request", "rejected")));
    }

    [TestCase(RefusalReason.InsufficientFunds, "AM04", null)]
    [TestCase(RefusalReason.AccountClosed, "AC04", null)]
    [TestCase(RefusalReason.AccountBlocked, "AC06", null)]
    [TestCase(RefusalReason.UnknownAccount, "AC01", "unknownAccount")]
    [TestCase(RefusalReason.CurrencyDiffers, "AM03", "currencyDiffers")]
    public async Task Each_reason_of_a_refusal_is_a_rejection_with_its_code_that_stands(RefusalReason reason, string code, string? loggedAsError)
    {
        var instruction = Instruction();
        Backend.Answer = new BookingAnswer.Refused(reason);
        TakingOutcome? outcome = null;
        Assert.That(async () => outcome = await Take(instruction), Throws.Nothing);

        var kept = await TheOne();
        var id = kept.Record.PaymentId;
        Assert.That(outcome, Is.EqualTo(new TakingOutcome.Answered(id, new PaymentAnswer.Rejected(code))));
        Assert.That((kept.Answers.Single().Answer, kept.Answers.Single().RejectionReason, kept.States.Single().State), Is.EqualTo(("rejected", code, "rejected")));

        Backend.Answer = new BookingAnswer.Booked();
        Assert.That(await Take(instruction), Is.EqualTo(outcome));
        Assert.That(Backend.Asked, Has.Count.EqualTo(1), "a rejection stands, whatever the backend would do now");

        // The bank's own records and the backend do not agree about the account: an operator is told (CH10 R10).
        var errors = Log.Entries.Where(entry => entry.Level == LogLevel.Error).Select(entry => entry.Message).ToList();
        Assert.That(errors, Has.Count.EqualTo(loggedAsError is null ? 0 : 1));
        if (loggedAsError is not null)
        {
            Assert.That(errors[0], Does.Contain(id).And.Contain(instruction.Account.Text).And.Contain(loggedAsError));
        }

        AssertNoPayeeIsLogged();
    }

    [Test]
    public async Task Try_again_later_writes_nothing_and_the_next_call_asks_for_the_same_booking()
    {
        var instruction = Instruction();
        Backend.Answer = new BookingAnswer.TryAgainLater("the canned backend is out of reach");

        Assert.That(await Take(instruction), Is.EqualTo(Later));

        var kept = await TheOne();
        Assert.That((kept.Answers.Count, kept.States.Single().State), Is.EqualTo((0, "received")));
        var warnings = Log.Entries.Where(entry => entry.Level == LogLevel.Warning).Select(entry => entry.Message).ToList();
        Assert.That(warnings, Has.Count.EqualTo(1));
        Assert.That(warnings[0], Does.Contain(kept.Record.PaymentId).And.Contain("the canned backend is out of reach"));

        Backend.Answer = new BookingAnswer.Booked();
        Assert.That(AnswerOf(await Take(instruction)), Is.EqualTo(Accepted));
        Assert.That(Backend.Asked.Select(asked => asked.Reference).Distinct(), Has.One.Items);
    }

    [Test]
    public async Task The_state_is_since_the_answer_and_the_record_since_it_was_received()
    {
        Backend.Before = (_, _) =>
        {
            Time.Advance(TimeSpan.FromSeconds(3));
            return Task.CompletedTask;
        };

        await Take(Instruction());

        var kept = await TheOne();
        Assert.That(kept.Answers, Has.Count.EqualTo(1));
        Assert.That((kept.Record.ReceivedAt, kept.Answers.Single().AnsweredAt, kept.States.Single().Since), Is.EqualTo((Now, Now.AddSeconds(3), Now.AddSeconds(3))));
    }

    [Test]
    public async Task With_no_backend_it_is_try_again_later_and_nothing_is_recorded()
    {
        Assert.That(await Taking(backend: null).Take(Instruction(), CancellationToken.None), Is.EqualTo(Later));

        Assert.That(await InStore(), Is.Empty);
    }

    // ---- R22: a stop after each step ----

    [Test]
    public async Task Stopped_before_the_record_is_committed_the_store_holds_nothing_and_a_request_is_a_first_one()
    {
        var instruction = Instruction();
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        Assert.That(async () => await Taking().Take(instruction, stop.Token), Throws.InstanceOf<OperationCanceledException>());

        Assert.That(await InStore(), Is.Empty);
        Assert.That(AnswerOf(await Take(instruction)), Is.EqualTo(Accepted));
    }

    [Test]
    public async Task Stopped_before_the_backend_books_the_next_asks_for_the_same_booking()
    {
        var instruction = Instruction();
        Backend.Before = (_, _) => throw new InvalidOperationException("The test ends the work here.");

        Assert.That(async () => await Take(instruction), Throws.InvalidOperationException);

        await AssertUnanswered(instruction, held: 0);
    }

    [Test]
    public async Task Stopped_after_the_backend_booked_and_its_answer_was_lost_the_next_finds_the_booking()
    {
        var instruction = Instruction();
        Backend.After = (_, _) => throw new InvalidOperationException("The test ends the work here.");

        Assert.That(async () => await Take(instruction), Throws.InvalidOperationException);

        await AssertUnanswered(instruction, held: 1);
    }

    [Test]
    public async Task Stopped_after_booked_and_before_the_answer_is_written_the_next_writes_accepted()
    {
        var instruction = Instruction();

        await StopAfterTheBackendAnswered(instruction);

        await AssertUnanswered(instruction, held: 1);
    }

    [Test]
    public async Task Stopped_after_refused_and_before_the_answer_is_written_the_next_may_be_accepted()
    {
        var instruction = Instruction();
        Backend.Answer = Refused;

        await StopAfterTheBackendAnswered(instruction);
        Backend.Answer = new BookingAnswer.Booked();

        await AssertUnanswered(instruction, held: 0);
    }

    // ---- R25: what is logged and counted ----

    [TestCase(false, "accepted")]
    [TestCase(true, "rejected")]
    public async Task Each_answer_written_is_logged_and_counted_once(bool refused, string word)
    {
        var instruction = Instruction();
        Backend.Answer = refused ? Refused : Backend.Answer;

        await Take(instruction);
        await Take(instruction);

        Assert.That(Meter.Answered, Is.EqualTo(new[] { (1L, word, "request") }));
        var said = Log.Entries.Where(entry => entry.Level == LogLevel.Information && entry.Message.Contains(word, StringComparison.Ordinal)).Select(entry => entry.Message).ToList();
        Assert.That(said, Has.Count.EqualTo(1));
        Assert.That(said[0], Does.Contain((await TheOne()).Record.PaymentId).And.Contain("request"));
        Assert.That(said[0].Contains("AM04", StringComparison.Ordinal), Is.EqualTo(refused));
        AssertNoPayeeIsLogged();
    }

    /// <summary>A first call for the instruction waits inside the backend until the test lets it go.</summary>
    private (Task Inside, Action Go) WaitInside(PaymentInstruction instruction)
    {
        var inside = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Backend.Before = async (asked, token) =>
        {
            if (asked.Account == instruction.Account)
            {
                inside.TrySetResult();
                await gate.Task.WaitAsync(Patience, token);
            }
        };
        return (inside.Task, () => gate.TrySetResult());
    }

    /// <summary>The call is cancelled once the backend has answered: the answer is not written.</summary>
    private async Task StopAfterTheBackendAnswered(PaymentInstruction instruction)
    {
        using var stop = new CancellationTokenSource();
        Backend.After = (_, _) => stop.CancelAsync();
        Assert.That(async () => await Taking().Take(instruction, stop.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    /// <summary>
    /// The record, its booking and the state received are there, and no answer. The next call then brings the
    /// instruction to accepted, and the backend was never asked for a second booking reference.
    /// </summary>
    private async Task AssertUnanswered(PaymentInstruction instruction, int held)
    {
        var kept = await TheOne();
        Assert.That((kept.Answers.Count, kept.States.Single().State, Backend.Held.Count), Is.EqualTo((0, "received", held)));
        (Backend.Before, Backend.After) = (null, null);

        Assert.That(await Take(instruction), Is.EqualTo(new TakingOutcome.Answered(kept.Record.PaymentId, Accepted)));

        Assert.That((await TheOne()).Answers, Has.Count.EqualTo(1));
        Assert.That(Backend.Asked.Select(asked => asked.Reference.Text).Distinct(), Is.EqualTo(new[] { kept.Bookings.Single().BookingReference }));
        Assert.That(Backend.Held, Has.Count.EqualTo(1));
    }
}
