using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;

namespace MyBank.Payments.Tests;

/// <summary>CH6 R18: completion takes up a return instruction, in a small host of the test's, on a fresh database.</summary>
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
            Backend.Answer = tick == 10 ? Booked : OutOfReach;
            Time.Advance(Interval);
        }

        await host.WaitForTicks(11);
        Assert.That(await SendBack(second, inward), Is.EqualTo(Rejected(await PaymentIdOf(second), "FF12")));
        Assert.That(Backend.Asked.Select(asked => asked.Reference).Distinct(), Has.One.Items);
    }
}
