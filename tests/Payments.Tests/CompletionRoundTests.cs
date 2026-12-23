using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Tests.Support;
using MyBank.Payments.Waiting;

namespace MyBank.Payments.Tests;

/// <summary>
/// CH11 R7, R8 and R10: completion goes on at each tick where the one before it ended, and round again, in a small host of the
/// test's, each on a fresh database. What waits is named by its booking reference, and is recorded a millisecond after the one before it when a test says nothing else.
/// </summary>
public sealed class CompletionRoundTests : GoingBackFixture
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    /// <summary>How many requests to the backend the test has looked at.</summary>
    private int _seen;

    protected override bool OnAFreshDatabase => true;

    public enum Kind
    {
        Instructions,
        Recalls,
    }

    [Test]
    public async Task A_hundred_that_never_get_an_answer_keep_nothing_after_them_waiting([Values] Kind kind)
    {
        var never = await Waiting(kind, 100);
        var after = await Waiting(kind, 20);
        Backend.AnswerTo = asked => after.Contains(asked.Reference.Text) ? Booked : OutOfReach;
        Time.Advance(Interval);

        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        Assert.That(await AskedInTick(host, 1), Is.EqualTo(never));
        Assert.That(await AskedInTick(host, 2), Is.EqualTo(after.Concat(never.Take(80))), "the 20 that came after them, and round again");
        Assert.That(Backend.Held.Select(held => held.Reference.Text), Is.EquivalentTo(after));
        Assert.That(await AskedInTick(host, 3), Is.EqualTo(never.Skip(80).Concat(never.Take(80))), "the 100 alone are left");

        var work = await new WaitingWorkReading(Contexts).Read(CancellationToken.None);
        Assert.That((work.Instructions + work.Recalls, work.Longest.Count), Is.EqualTo((100, 100)));
    }

    [Test]
    public async Task Each_tick_takes_the_hundred_after_the_last_and_goes_on_from_the_start([Values] Kind kind)
    {
        var all = await Waiting(kind, 250);
        Time.Advance(Interval);

        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        Assert.That(await AskedInTick(host, 1), Is.EqualTo(all[..100]));
        Assert.That(await AskedInTick(host, 2), Is.EqualTo(all[100..200]));
        Assert.That(await AskedInTick(host, 3), Is.EqualTo(all[200..].Concat(all[..50])));
        Assert.That(await AskedInTick(host, 4), Is.EqualTo(all[50..150]));

        // R10: the read of the waiting work, and the wait that it shows, know nothing of the round.
        var work = await new WaitingWorkReading(Contexts).Read(CancellationToken.None);
        Assert.That(work.Instructions + work.Recalls, Is.EqualTo(250));
        Assert.That(work.Longest.Select(item => item.Since), Is.EqualTo(Enumerable.Range(0, 100).Select(n => Now.AddMilliseconds(n))));
    }

    [Test]
    public async Task Fewer_than_a_hundred_are_each_asked_for_once_at_every_tick([Values] Kind kind)
    {
        var all = await Waiting(kind, 30);
        Time.Advance(Interval);

        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        for (var tick = 1; tick <= 3; tick++)
        {
            Assert.That(await AskedInTick(host, tick), Is.EqualTo(all));
        }
    }

    [Test]
    public async Task Instructions_and_recalls_have_a_place_each()
    {
        var instructions = await Waiting(Kind.Instructions, 150);
        var recalls = await Waiting(Kind.Recalls, 150);
        Time.Advance(Interval);

        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        Assert.That(await AskedInTick(host, 1), Is.EqualTo(instructions[..100].Concat(recalls[..100])));
        Assert.That(
            await AskedInTick(host, 2),
            Is.EqualTo(instructions[100..].Concat(instructions[..50]).Concat(recalls[100..]).Concat(recalls[..50])));
    }

    [Test]
    public async Task Of_those_that_wait_since_the_same_time_the_payment_id_decides()
    {
        await Waiting(Kind.Instructions, 150, apart: TimeSpan.Zero);
        var all = (await InStore()).OrderBy(kept => kept.Record.PaymentId, StringComparer.Ordinal).Select(kept => kept.Bookings.Single().BookingReference).ToList();
        Time.Advance(Interval);

        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        Assert.That(await AskedInTick(host, 1), Is.EqualTo(all[..100]));
        Assert.That(await AskedInTick(host, 2), Is.EqualTo(all[100..].Concat(all[..50])));
    }

    [Test]
    public async Task One_that_has_not_waited_for_an_interval_is_not_asked_for_wherever_the_place_is()
    {
        var old = await Waiting(Kind.Instructions, 3);
        Time.Advance(Interval);
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        Assert.That(await AskedInTick(host, 1), Is.EqualTo(old));

        Time.Advance(TimeSpan.FromSeconds(1));
        var young = await Waiting(Kind.Instructions, 1);
        var rest = Interval - TimeSpan.FromSeconds(1) - TimeSpan.FromMilliseconds(1);
        Assert.That(await AskedInTick(host, 2, rest), Is.EqualTo(old), "it is the next after the place, and not a minute old");

        Assert.That(await AskedInTick(host, 3), Is.EqualTo(young.Concat(old)));
    }

    [Test]
    public async Task A_worker_that_starts_begins_at_the_oldest()
    {
        var all = await Waiting(Kind.Instructions, 150);
        Time.Advance(Interval);
        await using (var first = await PaymentsHost.StartCompletion(Store, Backend, Time))
        {
            Assert.That(await AskedInTick(first, 1), Is.EqualTo(all[..100]));
        }

        await using var second = await PaymentsHost.StartCompletion(Store, Backend, Time);
        Assert.That(await AskedInTick(second, 1), Is.EqualTo(all[..100]));
    }

    [Test]
    public async Task A_tick_whose_read_fails_leaves_the_place()
    {
        var all = await Waiting(Kind.Instructions, 150);
        Time.Advance(Interval);
        await using var host = await PaymentsHost.StartCompletion(Store, Backend, Time);
        Assert.That(await AskedInTick(host, 1), Is.EqualTo(all[..100]));

        await AsOwner("DENY SELECT ON payments.PaymentState TO payments_module");
        Assert.That(await AskedInTick(host, 2), Is.Empty);
        Assert.That(host.Logs.Entries.Count(entry => entry.Level == LogLevel.Error), Is.EqualTo(1));

        await AsOwner("REVOKE SELECT ON payments.PaymentState FROM payments_module");
        Assert.That(await AskedInTick(host, 3), Is.EqualTo(all[100..].Concat(all[..50])));
    }

    /// <summary>Records so many that get no answer from the backend. Gives back their booking references, in the order in which they wait.</summary>
    private async Task<List<string>> Waiting(Kind kind, int count, TimeSpan? apart = null)
    {
        Backend.Answer = OutOfReach;
        var arrived = new List<Arrived>();
        while (kind == Kind.Recalls && arrived.Count < count)
        {
            arrived.AddRange(await Task.WhenAll(Enumerable.Range(0, Math.Min(12, count - arrived.Count)).Select(_ => Arrives())));
        }

        var account = Account();
        var references = new List<string>();
        for (var n = 0; n < count; n++)
        {
            await (kind == Kind.Recalls ? Recall(NewRequest(), arrived[n].Id) : (Task)Take(Instruction() with { Account = account }));
            references.Add(Backend.Asked[^1].Reference.Text);
            Time.Advance(apart ?? TimeSpan.FromMilliseconds(1));
        }

        _seen = Backend.Asked.Count;
        return references;
    }

    /// <summary>
    /// What the backend was asked for in the tick with the number, by booking reference and in order. The time is moved on for every
    /// tick but the first, which comes when the host has started.
    /// </summary>
    private async Task<IReadOnlyList<string>> AskedInTick(PaymentsHost host, int tick, TimeSpan? after = null)
    {
        if (tick > 1)
        {
            Time.Advance(after ?? Interval);
        }

        await host.WaitForTicks(tick);
        var asked = Backend.Asked.Skip(_seen).Select(request => request.Reference.Text).ToList();
        _seen += asked.Count;
        return asked;
    }
}
