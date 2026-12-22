using Microsoft.Extensions.Logging;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;

namespace MyBank.Payments.Tests;

/// <summary>CH6 R18 and R27: completion takes up a return instruction, and a recall, in a small host of the test's, on a fresh database.</summary>
public sealed class GoingBackCompletionTests : GoingBackFixture
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override bool OnAFreshDatabase => true;

    [Test]
    public async Task A_return_instruction_left_without_an_answer_is_given_one_and_a_request_then_gets_it()
    {
        var inward = await Arrives();
        var instruction = ReturnFor(inward);
        Backend.Answer = OutOfReach;
        Assert.That(await SendBack(instruction, inward), Is.EqualTo(Later));
        Backend.Answer = Booked;
        Time.Advance(Interval);

        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await host.WaitForTicks(1);

        var kept = await TheOne();
        Assert.That(kept.Answers.Select(row => (row.Answer, row.AnsweredBy)), Is.EqualTo(new[] { ("accepted", "completion") }));
        Assert.That(kept.ReturnDebits.Select(row => (row.State, row.Since)), Is.EqualTo(new[] { ("booked", Now + Interval) }));
        Assert.That(await SendBack(instruction, inward), Is.EqualTo(Accepted(kept.Record.PaymentId)));
        Assert.That(Backend.Held, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_doubt_keeps_the_inward_payment_for_as_long_as_it_takes()
    {
        var inward = await Arrives();
        var (first, second) = (ReturnFor(inward), ReturnFor(inward));
        Backend.Answer = OutOfReach;
        await SendBack(first, inward);
        Time.Advance(Interval);
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);

        for (var tick = 1; tick <= 10; tick++)
        {
            await host.WaitForTicks(tick);
            Assert.That(Backend.Asked, Has.Count.EqualTo(1 + tick));
            Assert.That(await SendBack(second, inward), Is.EqualTo(Later), $"after the tick {tick}");
            Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(new RecallOutcome.TryAgainLater()), $"after the tick {tick}");
            Backend.Answer = tick == 10 ? Booked : OutOfReach;
            Time.Advance(Interval);
        }

        await host.WaitForTicks(11);
        Assert.That(await SendBack(second, inward), Is.EqualTo(Rejected(await PaymentIdOf(second), "FF12")));
        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(new RecallOutcome.AlreadyReturned()));
        Assert.That(Backend.Asked.Select(asked => asked.Reference).Distinct(), Has.One.Items);
    }

    // ---- R27: recalls ----

    [Test]
    public async Task A_recall_left_without_an_outcome_is_given_one_and_a_repeat_then_gets_it()
    {
        var inward = await Arrives();
        var request = NewRequest();
        Backend.Answer = OutOfReach;
        Assert.That(await Recall(request, inward.Id), Is.EqualTo(new RecallOutcome.TryAgainLater()));
        Backend.Answer = Booked;
        Time.Advance(Interval);

        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await host.WaitForTicks(1);

        Assert.That((await InStore(inward)).ReturnDebits.Select(row => (row.State, row.Since)), Is.EqualTo(new[] { ("booked", Now + Interval) }));
        Assert.That(host.Logs.Entries.Select(entry => entry.Message), Has.One.EqualTo($"The recall of the inward payment {inward.Id} is recalled, written by completion."));
        Assert.That(await Recall(request, inward.Id), Is.EqualTo(new RecallOutcome.Recalled()));
        Assert.That((Backend.Asked.Count, Backend.Held.Count), Is.EqualTo((2, 1)));
    }

    [Test]
    public async Task A_recall_is_asked_for_at_every_tick_once_it_is_one_interval_old()
    {
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await host.WaitForTicks(1);
        Time.Advance(TimeSpan.FromSeconds(1));
        var inward = await Arrives();
        Backend.Answer = OutOfReach;
        await Recall(NewRequest(), inward.Id);

        Time.Advance(Interval - TimeSpan.FromSeconds(1));
        await host.WaitForTicks(2);
        Assert.That(Backend.Asked, Has.Count.EqualTo(1), "59 seconds old at the second tick");
        for (var tick = 3; tick <= 4; tick++)
        {
            Time.Advance(Interval);
            await host.WaitForTicks(tick);
            Assert.That(Backend.Asked, Has.Count.EqualTo(tick - 1));
        }

        Assert.That((await InStore(inward)).ReturnDebits.Single().State, Is.EqualTo("asking"));
    }

    [Test]
    public async Task At_most_100_recalls_are_taken_up_at_a_tick_the_oldest_first_and_after_the_instructions()
    {
        Backend.Answer = OutOfReach;
        var recalled = new List<string>();
        var inwards = new List<Arrived>();
        foreach (var some in Enumerable.Repeat(12, 10))
        {
            inwards.AddRange(await Task.WhenAll(Enumerable.Range(0, some).Select(_ => Arrives())));
        }

        foreach (var inward in inwards)
        {
            await Recall(NewRequest(), inward.Id);
            recalled.Add(Backend.Asked[^1].Reference.Text);
            Time.Advance(TimeSpan.FromMilliseconds(1));
        }

        await Take(Instruction());
        var instruction = Backend.Asked[^1].Reference.Text;
        Backend.Answer = Booked;
        Time.Advance(Interval);
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await host.WaitForTicks(1);
        Assert.That(Backend.Asked.Skip(121).Select(asked => asked.Reference.Text), Is.EqualTo(recalled.Take(100).Prepend(instruction)));

        Time.Advance(Interval);
        await host.WaitForTicks(2);
        Assert.That(Backend.Asked.Skip(121).Select(asked => asked.Reference.Text), Is.EqualTo(recalled.Prepend(instruction)));
        Assert.That(Backend.MostAtOnce, Is.EqualTo(1));
    }

    [Test]
    public async Task A_failure_on_one_recall_does_not_end_the_tick()
    {
        Backend.Answer = OutOfReach;
        var inwards = new[] { await Arrives(), await Arrives(), await Arrives() };
        foreach (var inward in inwards)
        {
            await Recall(NewRequest(), inward.Id);
        }

        var failing = Backend.Asked[0].Reference;
        Backend.Answer = Booked;
        Backend.Before = (asked, _) => asked.Reference == failing ? throw new InvalidOperationException("The canned backend fails.") : Task.CompletedTask;
        Time.Advance(Interval);

        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        await host.WaitForTicks(1);

        var states = new List<string>();
        foreach (var inward in inwards)
        {
            states.Add((await InStore(inward)).ReturnDebits.Single().State);
        }

        Assert.That(states, Is.EqualTo(new[] { "asking", "booked", "booked" }));
        Assert.That(host.Logs.Entries.Where(entry => entry.Level == LogLevel.Error).Select(entry => entry.Message).ToList(), Has.Count.EqualTo(1).And.All.Contains(inwards[0].Id));
    }
}
