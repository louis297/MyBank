using System.Diagnostics.Metrics;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Payments.Tests;

/// <summary>CH5 R13 to R18, R23 and R34: clearing, each test on a fresh database.</summary>
public sealed class ClearingTests : ClearingFixture
{
    private static readonly BookingAnswer OutOfReach = new BookingAnswer.TryAgainLater("the canned backend is out of reach");

    protected override bool OnAFreshDatabase => true;

    // ---- R14: the ticks ----

    [Test]
    public async Task The_first_tick_comes_when_the_host_has_started_and_the_next_one_interval_after()
    {
        var number = await AskForWindow();
        var host = await StartClearing();
        Assert.That((await Read(number))!.State, Is.EqualTo("settled"));

        Time.Advance(ClearingSettings.Default.Interval - TimeSpan.FromSeconds(1));
        await Task.Delay(300);
        Assert.That(host.Ticks, Is.EqualTo(1));

        Time.Advance(TimeSpan.FromSeconds(1));
        await host.WaitForTicks(2);
    }

    [Test]
    public async Task With_no_window_nothing_happens()
    {
        await Take(Instruction());
        var payment = Inward();
        await Inject(NewRequest(), payment);
        var host = await StartClearing();

        await Tick(host, times: 9);

        Assert.That((await TheOne()).States.Single().State, Is.EqualTo("accepted"));
        Assert.That(await ClearingOf(payment), Is.EqualTo(("waiting", (int?)null)));
        Assert.That(CreditsAsked, Is.Empty);
    }

    [Test]
    public async Task With_no_backend_no_tick_comes_and_a_window_stays_requested()
    {
        var number = await AskForWindow();

        await using var host = await PaymentsHost.StartClearing(Store, backend: null, Time);
        await Task.Delay(300);
        Time.Advance(ClearingSettings.Default.Interval);
        await Task.Delay(300);

        Assert.That((host.Ticks, (await Read(number))!.State), Is.EqualTo((0, "requested")));
    }

    // ---- R15 to R17: a window ----

    [Test]
    public async Task A_window_sends_what_was_accepted_and_books_what_waits()
    {
        await Take(Instruction());
        var payment = Inward();
        await Inject(NewRequest(), payment);
        var number = await AskForWindow();
        Time.Advance(TimeSpan.FromSeconds(3));

        var host = await StartClearing();

        var at = Now + TimeSpan.FromSeconds(3);
        Assert.That(await Read(number), Is.EqualTo(new WindowReport(number, "settled", Operator, Now, at, at, 1, 1, 0, 0)));
        var state = (await TheOne()).States.Single();
        Assert.That((state.State, state.WindowNumber, state.Since), Is.EqualTo(("sent", (int?)number, at)));
        var kept = (await InwardInStore(payment.Account)).Single();
        Assert.That(kept.Clearing.Select(row => (row.State, row.WindowNumber, row.Since)), Is.EqualTo(new[] { ("booked", (int?)number, at) }));
        Assert.That(
            CreditsAsked,
            Is.EqualTo(new[] { BookingRequest.Of(payment.Account, Direction.Credit, Nzd(250m), BookingReference.Of(kept.Bookings.Single().BookingReference)) }));
        var said = SaidByClearing(host);
        Assert.That(said, Is.EqualTo(new[]
        {
            $"Cut off the settlement window {number}. Payments sent: 1. Credits to book: 1.",
            $"Booked the credit of the inward payment {kept.Record.InwardPaymentId}, in the settlement window {number}.",
            $"The settlement window {number} is settled.",
        }));
    }

    [Test]
    public async Task What_has_no_answer_and_what_was_rejected_is_not_sent_and_what_comes_after_the_cut_off_is_for_the_next_window()
    {
        Backend.Answer = OutOfReach;
        await Take(Instruction());
        Backend.Answer = new BookingAnswer.Refused(RefusalReason.InsufficientFunds);
        await Take(Instruction());
        Backend.Answer = new BookingAnswer.Booked();
        await AskForWindow();
        var host = await StartClearing();
        var payment = Inward();
        await Inject(NewRequest(), payment);

        await Tick(host);

        Assert.That((await InStore()).Select(kept => kept.States.Single().State), Is.EquivalentTo(new[] { "received", "rejected" }));
        Assert.That(await ClearingOf(payment), Is.EqualTo(("waiting", (int?)null)));

        var next = await AskForWindow();
        await Tick(host);
        Assert.That(await ClearingOf(payment), Is.EqualTo(("booked", (int?)next)));
    }

    [Test]
    public async Task An_empty_window_is_settled_in_the_tick_of_its_cut_off()
    {
        var number = await AskForWindow();

        await StartClearing();

        Assert.That(await Read(number), Is.EqualTo(new WindowReport(number, "settled", Operator, Now, Now, Now, 0, 0, 0, 0)));
    }

    [Test]
    public async Task Of_two_windows_that_wait_the_first_has_the_batch()
    {
        await Take(Instruction());
        await Inject(NewRequest(), Inward());
        var (first, second) = (await AskForWindow(), await AskForWindow());

        await StartClearing();

        Assert.That(await Read(first), Is.EqualTo(new WindowReport(first, "settled", Operator, Now, Now, Now, 1, 1, 0, 0)));
        Assert.That(await Read(second), Is.EqualTo(new WindowReport(second, "settled", Operator, Now, Now, Now, 0, 0, 0, 0)));
    }

    [Test]
    public async Task Amounts_in_other_currencies_are_asked_for_as_they_are()
    {
        await Inject(NewRequest(), Inward() with { Amount = Money.Of(1050m, Currency.FromCode("JPY")) });
        await Inject(NewRequest(), Inward() with { Amount = Money.Of(1.234m, Currency.FromCode("KWD")) });
        await AskForWindow();

        await StartClearing();

        Assert.That(CreditsAsked.Select(asked => asked.Amount.ToLogText()), Is.EquivalentTo(new[] { "1050 JPY", "1.234 KWD" }));
    }

    // ---- R16: what the backend answers ----

    [Test]
    public async Task A_credit_is_asked_for_at_every_tick_for_as_long_as_it_takes()
    {
        var payment = Inward();
        await Inject(NewRequest(), payment);
        var number = await AskForWindow();
        Backend.Answer = OutOfReach;
        var host = await StartClearing();

        for (var tick = 1; tick <= 10; tick++)
        {
            Assert.That(CreditsAsked, Has.Count.EqualTo(tick));
            Assert.That(await ClearingOf(payment), Is.EqualTo(("settling", (int?)number)));
            Assert.That((await Read(number))!.State, Is.EqualTo("settling"));
            Assert.That(host.Logs.Entries.Count(entry => entry.Level == LogLevel.Warning), Is.EqualTo(tick));
            Backend.Answer = tick == 10 ? new BookingAnswer.Booked() : OutOfReach;
            await Tick(host);
        }

        Assert.That(await ClearingOf(payment), Is.EqualTo(("booked", (int?)number)));
        Assert.That((await Read(number))!.State, Is.EqualTo("settled"));
        Assert.That(CreditsAsked.Select(asked => asked.Reference).Distinct(), Has.One.Items);
    }

    [Test]
    public async Task A_credit_that_is_never_booked_keeps_nothing_else_back()
    {
        var (stuck, other) = (Inward(), Inward());
        await Inject(NewRequest(), stuck);
        await Inject(NewRequest(), other);
        Backend.AnswerTo = asked => asked.Account == stuck.Account ? OutOfReach : null;
        var first = await AskForWindow();
        var host = await StartClearing();
        Assert.That((await ClearingOf(other)).State, Is.EqualTo("booked"));

        await Take(Instruction());
        var second = await AskForWindow();
        await Tick(host);

        Assert.That((await Read(second))!.State, Is.EqualTo("settled"));
        var state = (await TheOne()).States.Single();
        Assert.That((state.State, state.WindowNumber), Is.EqualTo(("sent", (int?)second)));
        var report = (await Read(first))!;
        Assert.That((report.State, report.Bookings, report.BookingsNotBooked), Is.EqualTo(("settling", 2, 1)));
    }

    [Test]
    public async Task A_credit_that_is_refused_for_lack_of_money_is_a_fault_and_is_asked_for_again()
    {
        var payment = Inward();
        await Inject(NewRequest(), payment);
        var number = await AskForWindow();
        Backend.Answer = new BookingAnswer.Refused(RefusalReason.InsufficientFunds);

        var host = await StartClearing();

        Assert.That(await ClearingOf(payment), Is.EqualTo(("settling", (int?)number)));
        Assert.That((await Read(number))!.State, Is.EqualTo("settling"));
        Assert.That(host.Logs.Entries.Count(entry => entry.Level == LogLevel.Error), Is.EqualTo(1));

        await Tick(host);
        Assert.That(CreditsAsked, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task At_most_100_credits_are_asked_for_at_a_tick_and_one_after_the_other()
    {
        var account = Account();
        for (var n = 0; n < 120; n++)
        {
            await Inject(NewRequest(), Inward(account));
        }

        Backend.Before = (_, token) => Task.Delay(1, token);
        var number = await AskForWindow();
        var host = await StartClearing();
        Assert.That(CreditsAsked, Has.Count.EqualTo(100));
        Assert.That(CreditsAsked.Select(asked => asked.Reference.Text), Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal));
        Assert.That((await Read(number))!.BookingsNotBooked, Is.EqualTo(20));

        await Tick(host);

        Assert.That(CreditsAsked.Select(asked => asked.Reference).Distinct().Count(), Is.EqualTo(120));
        Assert.That(CreditsAsked, Has.Count.EqualTo(120));
        Assert.That((await Read(number))!.State, Is.EqualTo("settled"));
        Assert.That(Backend.MostAtOnce, Is.EqualTo(1));
    }

    [Test]
    public async Task A_failure_on_one_credit_does_not_end_the_tick()
    {
        var (failing, second, third) = (Inward(), Inward(), Inward());
        foreach (var payment in new[] { failing, second, third })
        {
            await Inject(NewRequest(), payment);
        }

        Backend.Before = (asked, _) => asked.Account == failing.Account ? throw new InvalidOperationException("The canned backend fails.") : Task.CompletedTask;
        await AskForWindow();

        var host = await StartClearing();

        Assert.That(((await ClearingOf(failing)).State, (await ClearingOf(second)).State, (await ClearingOf(third)).State), Is.EqualTo(("settling", "booked", "booked")));
        Assert.That(host.Logs.Entries.Count(entry => entry.Level == LogLevel.Error), Is.EqualTo(1));
    }

    // ---- R18: a stop after each step ----

    [Test]
    public async Task Stopped_before_the_window_is_recorded_the_operators_repeat_records_it()
    {
        var request = NewRequest();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        Assert.That(
            async () => await new WindowRequesting(Contexts, Time, Logger<WindowRequesting>()).Request(request, Operator, cancelled.Token),
            Throws.InstanceOf<OperationCanceledException>());
        var host = await StartClearing();
        Assert.That(SaidByClearing(host), Is.Empty);

        var outcome = (RequestWindowOutcome.Recorded)await AskForWindow(request);
        await Tick(host);

        Assert.That((await Read(outcome.WindowNumber))!.State, Is.EqualTo("settled"));
    }

    [Test]
    public async Task Stopped_after_the_cut_off_and_before_the_backend_holds_the_credit_the_next_tick_asks_for_it()
    {
        var (payment, number) = await StoppedInTheTick(() => Backend.Before = (_, _) => throw new InvalidOperationException("The test ends the work here."));

        Assert.That(Backend.Held.Count(held => held.Direction == Direction.Credit), Is.Zero);
        Assert.That(((await Read(number))!.State, await ClearingOf(payment), (await TheOne()).States.Single().State), Is.EqualTo(("settling", ("settling", (int?)number), "sent")));

        await AssertTheNextTickSettles(payment, number, asked: 2);
    }

    [Test]
    public async Task Stopped_after_the_backend_booked_and_its_answer_was_lost_the_next_tick_books_nothing_again()
    {
        var (payment, number) = await StoppedInTheTick(() => Backend.After = (_, _) => throw new InvalidOperationException("The test ends the work here."));

        Assert.That(Backend.Held.Count(held => held.Direction == Direction.Credit), Is.EqualTo(1));
        Assert.That(await ClearingOf(payment), Is.EqualTo(("settling", (int?)number)));

        await AssertTheNextTickSettles(payment, number, asked: 2);
    }

    [Test]
    public async Task Stopped_after_the_backend_answered_and_before_that_is_written_the_next_tick_writes_it()
    {
        using var stop = new CancellationTokenSource();
        await Take(Instruction());
        var payment = Inward();
        await Inject(NewRequest(), payment);
        var number = await AskForWindow();
        Backend.After = async (_, _) => await stop.CancelAsync();

        Assert.That(async () => await OneTick().Run(stop.Token), Throws.InstanceOf<OperationCanceledException>());

        Assert.That(Backend.Held.Count(held => held.Direction == Direction.Credit), Is.EqualTo(1));
        Assert.That((await ClearingOf(payment), (await Read(number))!.State), Is.EqualTo((("settling", (int?)number), "settling")));
        await AssertTheNextTickSettles(payment, number, asked: 2);
    }

    [Test]
    public async Task Stopped_when_every_credit_is_booked_and_before_the_window_is_settled_the_next_tick_settles_it()
    {
        var (payment, number) = await StoppedInTheTick(() => Backend.After = (_, _) => throw new InvalidOperationException("The test ends the work here."));
        Assert.That(await Statements.ErrorOf(Store, "UPDATE payments.ClearingBooking SET State = N'booked'"), Is.Null);

        await AssertTheNextTickSettles(payment, number, asked: 1);
    }

    /// <summary>One tick with an accepted instruction, an inward payment and a window, which the test ends on its way.</summary>
    private async Task<(InwardPayment Payment, int Number)> StoppedInTheTick(Action end)
    {
        await Take(Instruction());
        var payment = Inward();
        await Inject(NewRequest(), payment);
        var number = await AskForWindow();
        end();
        await OneTick().Run(CancellationToken.None);
        return (payment, number);
    }

    private async Task AssertTheNextTickSettles(InwardPayment payment, int number, int asked)
    {
        (Backend.Before, Backend.After) = (null, null);

        await StartClearing();

        Assert.That(await ClearingOf(payment), Is.EqualTo(("booked", (int?)number)));
        Assert.That(((await Read(number))!.State, (await TheOne()).States.Single().State), Is.EqualTo(("settled", "sent")));
        Assert.That((CreditsAsked.Count, CreditsAsked.Select(credit => credit.Reference).Distinct().Count()), Is.EqualTo((asked, 1)));
        Assert.That(Backend.Held.Count(held => held.Direction == Direction.Credit), Is.EqualTo(1));
    }

    // ---- R14: the clearing lock ----

    [Test]
    public async Task While_another_holds_the_clearing_lock_a_tick_changes_nothing()
    {
        await using var connection = new SqlConnection(Store);
        await connection.OpenAsync();
        var held = await SessionLock.TryTake(connection, ClearingTick.LockName, CancellationToken.None);
        Assert.That(held, Is.Not.Null);
        var number = await AskForWindow();
        var host = await StartClearing();
        Assert.That((await Read(number))!.State, Is.EqualTo("requested"));

        await held!.DisposeAsync();
        await Tick(host);

        Assert.That((await Read(number))!.State, Is.EqualTo("settled"));
    }

    [Test]
    public async Task A_tick_that_loses_its_connection_asks_for_nothing_more_and_the_next_one_gets_the_lock()
    {
        await Inject(NewRequest(), Inward());
        await Inject(NewRequest(), Inward());
        var number = await AskForWindow();
        Backend.Before = async (_, _) =>
        {
            Backend.Before = null;
            await EndTheSessionThatHolds(ClearingTick.LockName);
        };

        var host = await StartClearing();
        Assert.That(CreditsAsked, Has.Count.EqualTo(1), "without the lock the tick asks for nothing");

        await Tick(host);
        Assert.That((await Read(number))!.State, Is.EqualTo("settled"));
        Assert.That(Backend.Held, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Of_two_workers_that_tick_a_hundred_times_one_at_a_time_is_at_work()
    {
        var windows = new List<int>();
        var ticking = Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            var tick = OneTick();
            for (var n = 0; n < 100; n++)
            {
                await tick.Run(CancellationToken.None);
                await Task.Delay(2);
            }
        })).ToList();
        for (var n = 0; n < 10; n++)
        {
            await Inject(NewRequest(), Inward());
            windows.Add(await AskForWindow());
        }

        await Task.WhenAll(ticking);
        await OneTick().Run(CancellationToken.None);

        foreach (var number in windows)
        {
            Assert.That((await Read(number))!.State, Is.EqualTo("settled"));
            Assert.That(Log.Entries.Count(entry => entry.Message.StartsWith($"Cut off the settlement window {number}.", StringComparison.Ordinal)), Is.EqualTo(1));
        }

        Assert.That((CreditsAsked.Count, CreditsAsked.Select(asked => asked.Reference).Distinct().Count(), Backend.MostAtOnce), Is.EqualTo((10, 10, 1)));
    }

    [Test]
    public async Task A_host_asked_to_stop_ends_the_credit_it_is_at_and_asks_for_no_other()
    {
        var payments = new[] { Inward(), Inward() };
        await Inject(NewRequest(), payments[0]);
        await Inject(NewRequest(), payments[1]);
        await AskForWindow();
        var inside = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answers = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Backend.Before = async (_, token) =>
        {
            inside.TrySetResult();
            await answers.Task.WaitAsync(token);
        };
        await using var host = await PaymentsHost.StartClearing(Store, Backend, Time);
        await PaymentsHost.Until(() => inside.Task.IsCompleted);

        var end = await host.AskToStop();
        answers.SetResult();
        await end.WaitAsync(TimeSpan.FromSeconds(20));

        var states = new[] { (await ClearingOf(payments[0])).State, (await ClearingOf(payments[1])).State };
        Assert.That(states, Is.EquivalentTo(new[] { "booked", "settling" }));
        Assert.That(CreditsAsked, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_host_asked_to_stop_while_clearing_waits_20_seconds_for_a_backend_that_does_not_answer()
    {
        var payment = Inward();
        await Inject(NewRequest(), payment);
        await AskForWindow();
        var inside = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Backend.Before = (_, token) =>
        {
            inside.TrySetResult();
            return Task.Delay(Timeout.Infinite, token);
        };
        await using var host = await PaymentsHost.StartClearing(Store, Backend, Time);
        await PaymentsHost.Until(() => inside.Task.IsCompleted);

        var end = await host.AskToStop();
        Time.Advance(TimeSpan.FromSeconds(19));
        await Task.Delay(300);
        Assert.That(end.IsCompleted, Is.False);
        Time.Advance(TimeSpan.FromSeconds(1));
        await end.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.That((await ClearingOf(payment)).State, Is.EqualTo("settling"));
    }

    [Test]
    public async Task A_backend_that_fails_as_it_is_cut_off_is_logged_and_clearing_ends_as_a_stop_ends_it()
    {
        var payment = Inward();
        await Inject(NewRequest(), payment);
        await AskForWindow();
        var inside = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Backend.Before = CannedBookingBackend.FailsWhenCutOff(inside);
        await using var host = await PaymentsHost.StartClearing(Store, Backend, Time);
        await PaymentsHost.Until(() => inside.Task.IsCompleted);
        var work = host.WorkOf<ClearingWorker>();

        var end = await host.AskToStop();
        Time.Advance(TimeSpan.FromSeconds(20));
        Assert.That(async () => await end.WaitAsync(TimeSpan.FromSeconds(20)), Throws.Nothing);

        Assert.That(work.Status, Is.EqualTo(TaskStatus.RanToCompletion), work.Exception?.ToString());
        Assert.That(
            host.Logs.Entries.Where(entry => entry.Level >= LogLevel.Error).Select(entry => entry.Message),
            Is.EqualTo(new[] { "A tick of clearing failed. The next tick goes on from what the store holds." }));
        Assert.That((await ClearingOf(payment)).State, Is.EqualTo("settling"));
    }

    [Test]
    public async Task A_read_of_the_store_that_the_stop_cuts_off_is_logged_and_clearing_ends_as_a_stop_ends_it()
    {
        PaymentsHost host;
        Task work;
        Task end;

        // The tick waits where it reads the windows that were asked for, and the stop cuts that read off.
        await using (var held = await HeldTable.Take(Database, "payments.SettlementWindow"))
        {
            host = await PaymentsHost.StartClearing(Store, Backend, Time);
            work = host.WorkOf<ClearingWorker>();
            await held.UntilOneWaits(work);
            end = await host.AskToStop();
            Assert.That(async () => await end.WaitAsync(TimeSpan.FromSeconds(20)), Throws.Nothing);
        }

        await using var stopped = host;
        Assert.That(work.Status, Is.EqualTo(TaskStatus.RanToCompletion), work.Exception?.ToString());
        Assert.That(
            host.Logs.Entries.Where(entry => entry.Level >= LogLevel.Error).Select(entry => entry.Message),
            Is.EqualTo(new[] { "A tick of clearing failed. The next tick goes on from what the store holds." }));
    }

    // ---- R23: what is logged and counted ----

    /// <summary>What clearing logged that is not for debugging. The host has entries of its own.</summary>
    private static List<string> SaidByClearing(PaymentsHost host) =>
    [
        .. host.Logs.Entries.Where(entry => entry.Level >= LogLevel.Information && entry.Category.StartsWith("MyBank.Payments.Clearing", StringComparison.Ordinal)).Select(entry => entry.Message),
    ];

    [Test]
    public async Task Each_credit_that_is_booked_and_each_window_that_is_settled_is_counted_once()
    {
        var host = await StartClearing();
        using var meter = new ClearingMeter(host.Services.GetRequiredService<IMeterFactory>());
        await Inject(NewRequest(), Inward());
        await Inject(NewRequest(), Inward());
        await AskForWindow();

        await Tick(host, times: 2);

        Assert.That(meter.Counted, Is.EqualTo(new[] { ("bookings.booked", 1L, "inwardPayment"), ("bookings.booked", 1L, "inwardPayment"), ("windows.settled", 1L, (string?)null) }));
    }
}
