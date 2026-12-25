using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Payments.Completion;
using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;
using MyBank.Platform;

namespace MyBank.Payments.Tests;

/// <summary>CH4 R23 and R24: completion, in a small host of the test's, each on a fresh database.</summary>
public sealed class CompletionTests : PaymentsFixture
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private static readonly TakingOutcome Later = new TakingOutcome.TryAgainLater();
    private static readonly BookingAnswer OutOfReach = new BookingAnswer.TryAgainLater("the canned backend is out of reach");
    private static readonly BookingAnswer Booked = new BookingAnswer.Booked();

    protected override bool OnAFreshDatabase => true;

    [Test]
    public async Task The_first_tick_comes_when_the_host_has_started_and_the_next_one_interval_after()
    {
        await Unanswered();
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time, interval: "00:01:00");

        await host.WaitForTicks(1);
        Assert.That(Backend.Asked, Has.Count.EqualTo(2), "the request asked, and the first tick");
        Time.Advance(Interval - TimeSpan.FromSeconds(1));
        await Task.Delay(300);
        Assert.That(host.Ticks, Is.EqualTo(1));

        Time.Advance(TimeSpan.FromSeconds(1));
        await host.WaitForTicks(2);
        Assert.That(Backend.Asked, Has.Count.EqualTo(3));
    }

    [Test]
    public async Task An_instruction_left_without_an_answer_is_given_one_and_a_request_then_gets_it()
    {
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await host.WaitForTicks(1);
        Backend.Answer = OutOfReach;
        var instruction = Instruction();
        Assert.That(await Take(instruction), Is.EqualTo(Later));
        Backend.Answer = Booked;

        Time.Advance(Interval);
        await host.WaitForTicks(2);

        var kept = await TheOne();
        Assert.That(kept.Answers, Has.Count.EqualTo(1));
        Assert.That((kept.Answers[0].Answer, kept.Answers[0].AnsweredBy, kept.States.Single().Since), Is.EqualTo(("accepted", "completion", Now + Interval)));
        Assert.That(await Take(instruction), Is.EqualTo(new TakingOutcome.Answered(kept.Record.PaymentId, new PaymentAnswer.Accepted())));
        Assert.That(Backend.Asked, Has.Count.EqualTo(2));
        Assert.That(
            host.Logs.Entries.Where(entry => entry.Level == LogLevel.Information).Select(entry => entry.Message),
            Has.One.Contains(kept.Record.PaymentId).And.Contains("completion"));
    }

    [Test]
    public async Task An_instruction_recorded_less_than_one_interval_ago_is_not_taken_up()
    {
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await host.WaitForTicks(1);
        Time.Advance(TimeSpan.FromSeconds(1));
        Backend.Answer = OutOfReach;
        await Take(Instruction());

        Time.Advance(Interval - TimeSpan.FromSeconds(1));
        await host.WaitForTicks(2);
        Assert.That(Backend.Asked, Has.Count.EqualTo(1), "59 seconds old at the second tick");

        Time.Advance(Interval);
        await host.WaitForTicks(3);
        Assert.That(Backend.Asked, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task An_instruction_is_asked_for_at_every_tick_for_as_long_as_it_takes()
    {
        var id = await Unanswered();
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);

        for (var tick = 1; tick <= 10; tick++)
        {
            await host.WaitForTicks(tick);
            Assert.That(Backend.Asked, Has.Count.EqualTo(1 + tick));
            Assert.That((await TheOne()).States.Single().State, Is.EqualTo("received"));
            Assert.That(host.Logs.Entries.Count(entry => entry.Level == LogLevel.Warning && entry.Message.Contains(id, StringComparison.Ordinal)), Is.EqualTo(tick));
            Backend.Answer = tick == 10 ? Booked : OutOfReach;
            Time.Advance(Interval);
        }

        await host.WaitForTicks(11);
        Assert.That((await TheOne()).States.Single().State, Is.EqualTo("accepted"));
        Assert.That(Backend.Asked.Select(asked => asked.Reference).Distinct(), Has.One.Items);
    }

    [TestCase(RefusalReason.InsufficientFunds, "AM04")]
    [TestCase(RefusalReason.AccountClosed, "AC04")]
    public async Task A_refusal_is_written_as_a_rejection(RefusalReason reason, string code)
    {
        await Unanswered();
        Backend.Answer = new BookingAnswer.Refused(reason);
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await host.WaitForTicks(1);

        Assert.That((await TheOne()).Answers.Select(row => (row.Answer, row.RejectionReason, row.AnsweredBy)), Is.EqualTo(new[] { ("rejected", code, "completion") }));
    }

    [Test]
    public async Task A_booking_that_was_made_and_not_answered_is_accepted_and_not_made_again()
    {
        Backend.After = (_, _) => throw new InvalidOperationException("The test ends the work here.");
        Assert.That(async () => await Take(Instruction()), Throws.InvalidOperationException);
        Backend.After = null;
        Time.Advance(Interval);

        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await host.WaitForTicks(1);

        Assert.That((await TheOne()).Answers.Select(row => (row.Answer, row.AnsweredBy)), Is.EqualTo(new[] { ("accepted", "completion") }));
        Assert.That(Backend.Held, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task An_instruction_whose_lock_is_held_is_passed_over_until_the_next_tick()
    {
        var id = await Unanswered();
        Backend.Answer = Booked;
        await using var connection = new SqlConnection(Store);
        await connection.OpenAsync();
        var held = await SessionLock.TryTake(connection, Answering.LockName(id), CancellationToken.None);
        Assert.That(held, Is.Not.Null);

        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await host.WaitForTicks(1);
        Assert.That(Backend.Asked, Has.Count.EqualTo(1), "the request alone asked");
        await held!.DisposeAsync();

        Time.Advance(Interval);
        await host.WaitForTicks(2);
        Assert.That((await TheOne()).States.Single().State, Is.EqualTo("accepted"));
    }

    [Test]
    public async Task At_most_100_are_taken_up_at_a_tick_the_oldest_first_and_one_after_the_other()
    {
        Backend.Answer = OutOfReach;
        var account = Account();
        var recorded = new List<string>();
        for (var n = 0; n < 120; n++)
        {
            var instruction = Instruction() with { Account = account };
            await Take(instruction);
            recorded.Add(Backend.Asked[^1].Reference.Text);
            Time.Advance(TimeSpan.FromMilliseconds(1));
        }

        Backend.Answer = Booked;
        Backend.Before = (_, token) => Task.Delay(1, token);
        Time.Advance(Interval);
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await host.WaitForTicks(1);
        Assert.That(Backend.Asked.Skip(120).Select(asked => asked.Reference.Text), Is.EqualTo(recorded.Take(100)));

        Time.Advance(Interval);
        await host.WaitForTicks(2);
        Assert.That(Backend.Asked.Skip(120).Select(asked => asked.Reference.Text), Is.EqualTo(recorded));
        Assert.That(Backend.MostAtOnce, Is.EqualTo(1));
    }

    [Test]
    public async Task A_failure_on_one_does_not_end_the_tick()
    {
        await Unanswered();
        var failing = Backend.Asked[^1].Reference;
        Backend.Answer = OutOfReach;
        await Take(Instruction());
        await Take(Instruction());
        Time.Advance(Interval);
        Backend.Answer = Booked;
        Backend.Before = (asked, _) => asked.Reference == failing ? throw new InvalidOperationException("The canned backend fails.") : Task.CompletedTask;

        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await host.WaitForTicks(1);

        Assert.That((await InStore()).Select(kept => kept.States.Single().State), Is.EquivalentTo(new[] { "received", "accepted", "accepted" }));
        Assert.That(host.Logs.Entries.Count(entry => entry.Level == LogLevel.Error), Is.EqualTo(1));
    }

    [Test]
    public async Task A_host_asked_to_stop_ends_the_instruction_it_is_at_and_takes_up_no_other()
    {
        Backend.Answer = OutOfReach;
        await Take(Instruction());
        await Take(Instruction());
        Time.Advance(Interval);
        Backend.Answer = Booked;
        var inside = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answers = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Backend.Before = async (_, token) =>
        {
            inside.TrySetResult();
            await answers.Task.WaitAsync(token);
        };
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await PaymentsHost.Until(() => inside.Task.IsCompleted);

        var end = await host.AskToStop();
        answers.SetResult();
        await end.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.That((await InStore()).Select(kept => kept.States.Single().State), Is.EquivalentTo(new[] { "accepted", "received" }));
        Assert.That(Backend.Asked, Has.Count.EqualTo(3), "the two requests asked, and completion for one");
    }

    [Test]
    public async Task A_host_asked_to_stop_waits_20_seconds_for_a_backend_that_does_not_answer()
    {
        await Unanswered();
        var inside = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Backend.Before = (_, token) =>
        {
            inside.TrySetResult();
            return Task.Delay(Timeout.Infinite, token);
        };
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await PaymentsHost.Until(() => inside.Task.IsCompleted);

        var end = await host.AskToStop();
        Time.Advance(TimeSpan.FromSeconds(19));
        await Task.Delay(300);
        Assert.That(end.IsCompleted, Is.False);
        Time.Advance(TimeSpan.FromSeconds(1));
        await end.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.That((await TheOne()).States.Single().State, Is.EqualTo("received"));
    }

    [Test]
    public async Task A_backend_that_fails_as_it_is_cut_off_is_logged_and_completion_ends_as_a_stop_ends_it()
    {
        await Unanswered();
        var inside = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Backend.Before = CannedBookingBackend.FailsWhenCutOff(inside);
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await PaymentsHost.Until(() => inside.Task.IsCompleted);
        var work = host.WorkOf<CompletionWorker>();

        var end = await host.AskToStop();
        Time.Advance(TimeSpan.FromSeconds(20));
        Assert.That(async () => await end.WaitAsync(TimeSpan.FromSeconds(20)), Throws.Nothing);

        Assert.That(work.Status, Is.EqualTo(TaskStatus.RanToCompletion), work.Exception?.ToString());
        var errors = host.Logs.Entries.Where(entry => entry.Level >= LogLevel.Error).Select(entry => entry.Message).ToList();
        Assert.That(errors, Has.Count.EqualTo(1));
        Assert.That(errors[0], Does.StartWith("Completion failed on the instruction of the payment "));
        Assert.That((await TheOne()).States.Single().State, Is.EqualTo("received"));
    }

    [Test]
    public async Task A_read_of_the_store_that_the_stop_cuts_off_is_logged_and_completion_ends_as_a_stop_ends_it()
    {
        PaymentsHost host;
        Task work;
        Task end;

        // The tick waits where it reads the instructions that wait, and the stop cuts that read off.
        await using (var held = await HeldTable.Take(Database, "payments.PaymentState"))
        {
            host = await PaymentsHost.StartCompletion(Store, Backend, Time);
            work = host.WorkOf<CompletionWorker>();
            await held.UntilOneWaits(work);
            end = await host.AskToStop();
            Assert.That(async () => await end.WaitAsync(TimeSpan.FromSeconds(20)), Throws.Nothing);
        }

        await using var stopped = host;
        Assert.That(work.Status, Is.EqualTo(TaskStatus.RanToCompletion), work.Exception?.ToString());
        Assert.That(
            host.Logs.Entries.Where(entry => entry.Level >= LogLevel.Error).Select(entry => entry.Message),
            Is.EqualTo(new[] { "Completion could not read each instruction that waits. The next tick tries again." }));
    }

    [Test]
    public async Task With_no_backend_no_tick_comes()
    {
        await Unanswered();

        await using var host = await PaymentsHost.StartCompletion(Store, backend: null, Time);
        await Task.Delay(300);
        Time.Advance(Interval);
        await Task.Delay(300);

        Assert.That((host.Ticks, Backend.Asked.Count), Is.EqualTo((0, 1)));
    }

    /// <summary>An instruction that a request left without an answer, one interval ago. The backend stays out of reach. Gives back its payment id.</summary>
    private async Task<string> Unanswered()
    {
        Backend.Answer = OutOfReach;
        Assert.That(await Take(Instruction()), Is.EqualTo(Later));
        Time.Advance(Interval);
        return (await TheOne()).Record.PaymentId;
    }
}

/// <summary>CH4 R47: the setting of completion.</summary>
public sealed class CompletionSettingsTests
{
    [TestCase(null, 60)]
    [TestCase("00:00:01", 1)]
    [TestCase("01:00:00", 3600)]
    public void An_interval_in_its_form_is_no_problem(string? interval, int seconds)
    {
        Assert.That(CompletionSettings.Check(Configuration(interval)), Is.Empty);
        Assert.That(CompletionSettings.From(Configuration(interval)).Interval, Is.EqualTo(TimeSpan.FromSeconds(seconds)));
    }

    [TestCase("00:00:00")]
    [TestCase("01:00:01")]
    [TestCase("soon")]
    public void An_interval_outside_its_form_is_a_problem_that_names_the_variable(string interval) =>
        Assert.That(CompletionSettings.Check(Configuration(interval)), Has.Exactly(1).Contains("Payments__Completion__Interval"));

    private static IConfiguration Configuration(string? interval) => new ConfigurationBuilder()
        .AddInMemoryCollection(interval is null ? [] : new Dictionary<string, string?> { [CompletionSettings.IntervalKey] = interval })
        .Build();
}
