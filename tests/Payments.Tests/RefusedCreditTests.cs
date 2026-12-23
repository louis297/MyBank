using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;

namespace MyBank.Payments.Tests;

/// <summary>CH10 R13 to R15 and R23: a credit of clearing that the backend refuses, each test on a fresh database.</summary>
public sealed class RefusedCreditTests : GoingBackFixture
{
    private static readonly BookingAnswer Closed = new BookingAnswer.Refused(RefusalReason.AccountClosed);

    protected override bool OnAFreshDatabase => true;

    [TestCaseSource(nameof(TheFourReasons))]
    public async Task A_credit_that_is_refused_has_ended_and_its_window_settles(RefusalReason reason, string word, string code)
    {
        var inward = await Injected();
        var number = await AskForWindow();
        Backend.Answer = new BookingAnswer.Refused(reason);
        using var meter = new ClearingMeter(Meter.Factory);
        Time.Advance(TimeSpan.FromSeconds(3));

        await Ticks(1);

        var at = Now + TimeSpan.FromSeconds(3);
        var kept = (await InStore(inward)).Clearing.Single();
        Assert.That((kept.State, kept.RefusalReason, kept.WindowNumber, kept.Since), Is.EqualTo(("refused", word, (int?)number, at)));
        Assert.That(await Read(number), Is.EqualTo(new WindowReport(number, "settled", Operator, Now, at, at, 0, 1, 0, 1)));
        Assert.That(meter.Counted, Is.EqualTo(new[] { ("bookings.refused", 1L, $"inwardPayment {word}"), ("windows.settled", 1L, (string?)null) }));
        var errors = Log.Entries.Where(entry => entry.Level == LogLevel.Error).Select(entry => entry.Message).ToList();
        Assert.That(errors, Has.Count.EqualTo(1));
        Assert.That(errors[0], Does.Contain(inward.Id).And.Contain(inward.Payment.Account.Text).And.Contain(word).And.Contain($"window {number}"));
        AssertNobodyIsLogged(errors);

        Backend.Answer = Booked;
        await Ticks(2);
        Assert.That(Backend.Asked, Has.Count.EqualTo(1), "it is never asked for again");
        Assert.That((await InStore(inward)).Clearing.Single().State, Is.EqualTo("refused"));
    }

    [Test]
    public async Task Of_a_batch_of_two_one_is_booked_and_one_refused_and_the_window_is_settled()
    {
        var (booked, refused) = (await Injected(), await Injected());
        Backend.AnswerTo = asked => asked.Account == refused.Payment.Account ? Closed : null;
        var number = await AskForWindow();

        await Ticks(1);

        var report = (await Read(number))!;
        Assert.That((report.State, report.Bookings, report.BookingsNotBooked, report.BookingsRefused), Is.EqualTo(("settled", 2, 0, 1)));
        Assert.That(((await ClearingOf(booked.Payment)).State, (await ClearingOf(refused.Payment)).State), Is.EqualTo(("booked", "refused")));
    }

    [Test]
    public async Task A_window_that_waited_for_a_credit_settles_once_the_backend_refuses_it()
    {
        await Injected();
        var first = await AskForWindow();
        Backend.Answer = OutOfReach;
        await Ticks(1);
        var second = await AskForWindow();
        await Ticks(1);
        Assert.That(((await Read(first))!.State, (await Read(second))!.State), Is.EqualTo(("settling", "settled")));

        Backend.Answer = Closed;
        await Ticks(1);

        Assert.That((await Read(first))!.State, Is.EqualTo("settled"));
    }

    [Test]
    public async Task Stopped_after_the_refusal_and_before_it_is_written_the_next_tick_writes_what_it_is_then_told()
    {
        var inward = await Injected();
        await AskForWindow();
        Backend.Answer = Closed;
        using var stop = new CancellationTokenSource();
        Backend.After = (_, _) => stop.CancelAsync();
        Assert.That(async () => await OneTick().Run(stop.Token), Throws.InstanceOf<OperationCanceledException>());
        Assert.That((await ClearingOf(inward.Payment)).State, Is.EqualTo("settling"));

        (Backend.Answer, Backend.After) = (Booked, null);
        await Ticks(1);

        Assert.That((await ClearingOf(inward.Payment)).State, Is.EqualTo("booked"));
    }

    [Test]
    public async Task A_payment_that_came_back_and_whose_credit_is_refused_stays_sent_and_its_return_stays_recorded()
    {
        await Take(Instruction());
        await AskForWindow();
        await Ticks(1);
        var paymentId = (await TheOne()).Record.PaymentId;
        Assert.That(await Return(NewRequest(), paymentId), Is.EqualTo(new ReturnOutcome.Recorded()));
        var credit = BookingReference.Of((await Credit()).Booking.BookingReference);
        var known = await Known(credit);
        await AskForWindow();
        Backend.Answer = Closed;
        using var meter = new ClearingMeter(Meter.Factory);

        await Ticks(1);

        var clearing = (await Credit()).Clearing;
        Assert.That((clearing.State, clearing.RefusalReason), Is.EqualTo(("refused", "accountClosed")));
        Assert.That((await TheOne()).States.Single().State, Is.EqualTo("sent"));
        Assert.That(await Return(NewRequest(), paymentId), Is.EqualTo(new ReturnOutcome.AlreadyReturned()));
        Assert.That(await Known(credit), Is.EqualTo(known), "what is known of the booking is as it was");
        Assert.That(meter.Counted, Has.Member(("bookings.refused", 1L, "return accountClosed")));
        Assert.That(
            Log.Entries.Where(entry => entry.Level == LogLevel.Error).Select(entry => entry.Message),
            Has.One.Contains(paymentId).And.Contains((await TheOne()).Record.AccountNumber).And.Contains("accountClosed"));
    }

    [Test]
    public async Task An_inward_payment_whose_credit_was_refused_has_not_arrived_and_is_known_as_before()
    {
        var inward = await Injected();
        var known = await Known(inward.Credit);
        await AskForWindow();
        Backend.Answer = Closed;
        await Ticks(1);
        Backend.Answer = Booked;

        Assert.That(await Recall(NewRequest(), inward.Id), Is.EqualTo(new RecallOutcome.NotArrived("refused")));

        Assert.That((await InStore(inward)).Recall, Is.Null);
        Assert.That(await Known(inward.Credit), Is.EqualTo(known));
        Assert.That(known.Single(), Is.Not.Null);
    }

    private async Task Ticks(int times)
    {
        for (var tick = 0; tick < times; tick++)
        {
            await OneTick().Run(CancellationToken.None);
        }
    }
}
