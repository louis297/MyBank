using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyBank.Payments.Clearing;
using MyBank.Payments.Completion;
using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;

namespace MyBank.Payments.Tests;

/// <summary>CO2 R17: with a closed gate the payments module records no instruction and no recall, and asks for no booking. Each test is on a fresh database.</summary>
public sealed class BookingGateTests : GoingBackFixture
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override bool OnAFreshDatabase => true;

    [Test]
    public async Task A_payment_instruction_is_told_to_come_again_and_nothing_is_recorded_also_when_it_has_an_answer()
    {
        var answered = Instruction();
        var answer = await Take(answered);
        Assert.That(answer, Is.InstanceOf<TakingOutcome.Answered>());
        Gate.Closed = true;

        Assert.That(await Take(Instruction()), Is.EqualTo(Later), "a new instruction id");
        Assert.That(await Take(answered), Is.EqualTo(Later), "an instruction id that has an answer");

        Assert.That(await InStore(Customer), Has.Count.EqualTo(1));
        Assert.That(Backend.Asked, Has.Count.EqualTo(1));
        Gate.Closed = false;
        Assert.That(await Take(answered), Is.EqualTo(answer), "the first answer stands");
    }

    [Test]
    public async Task A_return_instruction_is_told_to_come_again_and_nothing_is_recorded_also_when_it_has_an_answer()
    {
        var (inward, other) = (await Arrives(), await Arrives());
        var answered = ReturnFor(inward);
        var answer = await SendBack(answered, inward);
        Assert.That(answer, Is.InstanceOf<TakingOutcome.Answered>());
        Gate.Closed = true;

        Assert.That(await SendBack(ReturnFor(other), other), Is.EqualTo(Later), "a new instruction id");
        Assert.That(await SendBack(ReturnFor(other), found: null), Is.EqualTo(Later), "one that the bank would reject with no backend asked");
        Assert.That(await SendBack(answered, inward), Is.EqualTo(Later), "an instruction id that has an answer");

        Assert.That(await InStore(Customer), Has.Count.EqualTo(1));
        Assert.That((await InStore(other)).ReturnDebits, Is.Empty);
        Assert.That(Backend.Asked, Has.Count.EqualTo(1));
        Gate.Closed = false;
        Assert.That(await SendBack(answered, inward), Is.EqualTo(answer), "the first answer stands");
    }

    [Test]
    public async Task A_recall_is_told_to_come_again_and_nothing_is_recorded()
    {
        var inward = await Arrives();
        Gate.Closed = true;

        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(new RecallOutcome.TryAgainLater()));

        var kept = await InStore(inward);
        Assert.That((kept.Recall, kept.ReturnDebits.Count), Is.EqualTo(((object?)null, 0)));
        Assert.That(Backend.Asked, Is.Empty);
    }

    [Test]
    public async Task A_tick_of_completion_does_nothing_until_the_gate_opens()
    {
        var inward = await Arrives();
        Backend.Answer = OutOfReach;
        var instruction = Instruction();
        await Take(instruction);
        await Recall(NewRequest(), inward.Id);
        Backend.Answer = Booked;
        var asked = Backend.Asked.Count;
        Gate.Closed = true;
        Time.Advance(Interval);

        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time, gate: Gate);
        await host.WaitForTicks(1);

        Assert.That(Backend.Asked, Has.Count.EqualTo(asked), "no booking is asked for");
        Assert.That((await TheOne()).States.Single().State, Is.EqualTo("received"));
        Assert.That((await InStore(inward)).ReturnDebits.Single().State, Is.EqualTo("asking"));

        Gate.Closed = false;
        Time.Advance(Interval);
        await host.WaitForTicks(2);

        Assert.That((await TheOne()).States.Single().State, Is.EqualTo("accepted"));
        Assert.That((await InStore(inward)).ReturnDebits.Single().State, Is.EqualTo("booked"));
        Assert.That(await Take(instruction), Is.InstanceOf<TakingOutcome.Answered>());
    }

    [Test]
    public async Task A_tick_of_clearing_cuts_nothing_off_books_nothing_and_settles_nothing_until_the_gate_opens()
    {
        Backend.Answer = OutOfReach;
        var settling = await Injected();
        var first = await AskForWindow();
        await OneTick().Run(CancellationToken.None);
        Assert.That(await ClearingOf(settling.Payment), Is.EqualTo(("settling", (int?)first)));
        var withNothingLeft = await AskForWindow();
        await Set(withNothingLeft, "settling");
        var requested = await AskForWindow();
        var waiting = await Injected();
        Backend.Answer = Booked;
        var asked = Backend.Asked.Count;
        Gate.Closed = true;

        await OneTick().Run(CancellationToken.None);

        Assert.That(Backend.Asked, Has.Count.EqualTo(asked), "no booking is asked for");
        Assert.That(await States(first, withNothingLeft, requested), Is.EqualTo(new[] { "settling", "settling", "requested" }));
        Assert.That(await ClearingOf(waiting.Payment), Is.EqualTo(("waiting", (int?)null)));

        Gate.Closed = false;
        await OneTick().Run(CancellationToken.None);

        Assert.That(await States(first, withNothingLeft, requested), Is.EqualTo(new[] { "settled", "settled", "settled" }));
        Assert.That(await ClearingOf(waiting.Payment), Is.EqualTo(("booked", (int?)requested)));
    }

    [Test]
    public async Task What_asks_no_backend_is_recorded_with_a_closed_gate()
    {
        var (paymentId, _, _) = await Sent();
        Gate.Closed = true;

        var inward = await Injected();
        Assert.That(await Return(NewRequest(), paymentId), Is.InstanceOf<ReturnOutcome.Recorded>());
        var window = await AskForWindow();

        Assert.That((await ClearingOf(inward.Payment)).State, Is.EqualTo("waiting"));
        Assert.That((await Credit()).Clearing.State, Is.EqualTo("waiting"));
        Assert.That(await States(window), Is.EqualTo(new[] { "requested" }));
    }

    [Test]
    public async Task A_gate_that_cannot_be_asked_ends_a_tick_of_completion_and_not_the_host()
    {
        Backend.Answer = OutOfReach;
        await Take(Instruction());
        Backend.Answer = Booked;
        Time.Advance(Interval);
        Gate.Throws = new InvalidOperationException("The gate of the test cannot be asked.");
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time, gate: Gate);
        await host.WaitForTicks(1);
        Assert.That(host.Logs.Entries.Where(entry => entry.Level == LogLevel.Error), Has.Exactly(1).Items);
        Assert.That((await TheOne()).States.Single().State, Is.EqualTo("received"));

        Gate.Throws = null;
        Time.Advance(Interval);
        await host.WaitForTicks(2);

        Assert.That((await TheOne()).States.Single().State, Is.EqualTo("accepted"));
    }

    /// <summary>CO2 R23: one entry for the worker, whichever of completion and clearing found the gate so.</summary>
    [Test]
    public async Task A_worker_tells_once_that_the_gate_is_closed_and_once_that_it_is_open_again()
    {
        await using var host = await PaymentsHost.StartBoth(Store, Backend, Time, Gate);
        await host.WaitForTicks(2);
        Assert.That(Told(), Is.Empty, "a gate that was always open is nothing to tell of");

        Gate.Closed = true;
        await Ticks(4);
        await Ticks(6);
        Assert.That(Told(), Is.EqualTo(new[] { LogLevel.Warning }));

        Gate.Closed = false;
        await Ticks(8);
        await Ticks(10);
        Assert.That(Told(), Is.EqualTo(new[] { LogLevel.Warning, LogLevel.Information }));

        async Task Ticks(int count)
        {
            Time.Advance(TimeSpan.FromSeconds(10));
            await host.WaitForTicks(count);
        }

        IReadOnlyList<LogLevel> Told() => [.. host.Logs.Entries.Where(entry => entry.Category == typeof(GateWatch).FullName).Select(entry => entry.Level)];
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task The_gate_is_the_one_that_the_host_composes_and_open_when_it_composes_none(bool before)
    {
        var configuration = new ConfigurationBuilder().Build();
        await using var without = new ServiceCollection().AddPayments(configuration, backend: null).BuildServiceProvider();
        Assert.That(await without.GetRequiredService<IBookingGate>().IsOpen(CancellationToken.None), Is.True);

        var services = new ServiceCollection();
        if (before)
        {
            services.AddSingleton<IBookingGate>(Gate).AddPayments(configuration, backend: null);
        }
        else
        {
            services.AddPayments(configuration, backend: null).AddSingleton<IBookingGate>(Gate);
        }

        await using var with = services.BuildServiceProvider();
        Assert.That(with.GetRequiredService<IBookingGate>(), Is.SameAs(Gate));
    }

    private async Task Set(int window, string state)
    {
        await using var context = Contexts.Create();
        await context.Windows.Where(row => row.WindowNumber == window)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, state).SetProperty(row => row.CutOffAt, Now));
    }

    private async Task<IReadOnlyList<string>> States(params int[] windows)
    {
        await using var context = Contexts.Create();
        var rows = await context.Windows.AsNoTracking().Where(row => windows.Contains(row.WindowNumber)).ToListAsync();
        return [.. windows.Select(window => rows.Single(row => row.WindowNumber == window).State)];
    }
}
