using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Payments.Tests.Support;

namespace MyBank.Payments.Tests;

/// <summary>CH5 R5: the return reasons.</summary>
public sealed class ReturnReasonTests
{
    [TestCase("AC01")]
    [TestCase("AC04")]
    [TestCase("AC06")]
    [TestCase("AG01")]
    [TestCase("MD07")]
    [TestCase("MS03")]
    public void Each_code_that_the_bank_gives_is_a_reason(string code)
    {
        Assert.That(ReturnReason.TryOf(code, out var reason), Is.True);
        Assert.That(reason!.Code, Is.EqualTo(code));
    }

    [TestCase("AM04")]
    [TestCase("ac04")]
    [TestCase("AC4")]
    [TestCase("AC044")]
    [TestCase("")]
    [TestCase(null)]
    public void Any_other_text_is_none(string? code) => Assert.That(ReturnReason.TryOf(code, out _), Is.False);
}

/// <summary>CH5 R12 and R16: a payment that comes back, each test on a fresh database.</summary>
public sealed class ReturnTests : ClearingFixture
{
    private static readonly ReturnOutcome Recorded = new ReturnOutcome.Recorded();
    private static readonly ReturnOutcome AlreadyReturned = new ReturnOutcome.AlreadyReturned();

    protected override bool OnAFreshDatabase => true;

    [Test]
    public async Task A_payment_that_was_not_sent_cannot_come_back()
    {
        await Take(Instruction());
        var accepted = (await TheOne()).Record.PaymentId;
        var (second, third) = (NewCustomer(), NewCustomer());
        Backend.Answer = new BookingAnswer.Refused(RefusalReason.InsufficientFunds);
        await Take(Instruction() with { CorporateCustomerId = second });
        Backend.Answer = new BookingAnswer.TryAgainLater("no answer in this test");
        await Take(Instruction() with { CorporateCustomerId = third });

        Assert.That(await Return(NewRequest(), accepted), Is.EqualTo(new ReturnOutcome.NotSent("accepted")));
        Assert.That(await Return(NewRequest(), (await TheOne(second)).Record.PaymentId), Is.EqualTo(new ReturnOutcome.NotSent("rejected")));
        Assert.That(await Return(NewRequest(), (await TheOne(third)).Record.PaymentId), Is.EqualTo(new ReturnOutcome.NotSent("received")));

        Assert.That(await Returns(), Is.Empty);
        Assert.That((await TheOne()).Bookings, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_payment_id_that_no_instruction_has_is_unknown() =>
        Assert.That(await Return(NewRequest(), "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37"), Is.EqualTo(new ReturnOutcome.UnknownPayment()));

    [Test]
    public async Task A_return_is_recorded_with_its_credit_which_waits_and_the_payment_stays_sent()
    {
        var (paymentId, _, _) = await Sent();
        var request = NewRequest();
        Time.Advance(TimeSpan.FromSeconds(7));

        Assert.That(await Return(request, paymentId), Is.EqualTo(Recorded));

        var at = Time.GetUtcNow();
        var row = (await Returns()).Single();
        Assert.That((row.PaymentId, row.RequestId, row.ReturnReason, row.RequestedBy, row.RequestedAt), Is.EqualTo((paymentId, request.Text, "AC04", Operator, at)));
        var credit = await Credit();
        Assert.That((credit.Booking.InwardPaymentId, credit.Booking.RecordedAt), Is.EqualTo(((string?)null, at)));
        Assert.That((credit.Clearing.State, credit.Clearing.WindowNumber), Is.EqualTo(("waiting", (int?)null)));
        Assert.That((await TheOne()).States.Single().State, Is.EqualTo("sent"));
        Assert.That(
            Log.Entries.Where(entry => entry.Level == LogLevel.Information && entry.Category.Contains("Return", StringComparison.Ordinal)).Select(entry => entry.Message),
            Is.EqualTo(new[] { $"Recorded that the payment {paymentId} comes back, with AC04, as {Operator} says." }));
    }

    [Test]
    public async Task The_same_again_is_recorded_once_and_other_content_is_refused()
    {
        var (paymentId, _, _) = await Sent();
        var request = NewRequest();
        await Return(request, paymentId);

        Assert.That(await Return(request, paymentId), Is.EqualTo(Recorded));
        Assert.That(await Return(request, paymentId, "AC06"), Is.EqualTo(new ReturnOutcome.RequestIdReused()));
        Assert.That(await Return(request, "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37"), Is.EqualTo(new ReturnOutcome.RequestIdReused()));

        Assert.That((await Returns()).Single().ReturnReason, Is.EqualTo("AC04"));
        Assert.That(Log.Entries.Count(entry => entry.Level == LogLevel.Warning), Is.EqualTo(2));
    }

    [Test]
    public async Task Another_request_for_the_same_payment_is_answered_already_returned()
    {
        var (paymentId, _, _) = await Sent();
        await Return(NewRequest(), paymentId);

        Assert.That(await Return(NewRequest(), paymentId), Is.EqualTo(AlreadyReturned));
        Assert.That(await Return(NewRequest(), paymentId, "AC06"), Is.EqualTo(AlreadyReturned));

        Assert.That((await Returns()).Single().ReturnReason, Is.EqualTo("AC04"));
        Assert.That((await TheOne()).Bookings, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Of_twenty_requests_at_once_one_is_recorded_and_the_others_are_answered_already_returned()
    {
        var (paymentId, _, _) = await Sent();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Return(NewRequest(), paymentId))));

        Assert.That(outcomes.Count(outcome => outcome == Recorded), Is.EqualTo(1));
        Assert.That(outcomes.Count(outcome => outcome == AlreadyReturned), Is.EqualTo(19));
        Assert.That(await Returns(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_no_uses_up_no_request_id()
    {
        await Take(Instruction());
        var paymentId = (await TheOne()).Record.PaymentId;
        var request = NewRequest();
        Assert.That(await Return(request, paymentId), Is.EqualTo(new ReturnOutcome.NotSent("accepted")));
        await AskForWindow();
        await StartClearing();

        Assert.That(await Return(request, paymentId), Is.EqualTo(Recorded));
    }

    [Test]
    public async Task The_next_window_books_the_credit_and_the_payment_is_returned()
    {
        var (paymentId, sentBy, host) = await Sent();
        var instruction = (await TheOne()).Record.Content();
        using var meter = new ClearingMeter(host.Services.GetRequiredService<IMeterFactory>());
        await Return(NewRequest(), paymentId);
        var second = await AskForWindow();

        await Tick(host);

        var credit = await Credit();
        Assert.That(CreditsAsked, Is.EqualTo(new[] { BookingRequest.Of(instruction.Account, Direction.Credit, Nzd(600m), BookingReference.Of(credit.Booking.BookingReference)) }));
        Assert.That(credit.Booking.BookingReference, Is.Not.EqualTo(Backend.Asked[0].Reference.Text));
        Assert.That((credit.Clearing.State, credit.Clearing.WindowNumber), Is.EqualTo(("booked", (int?)second)));
        var state = (await TheOne()).States.Single();
        Assert.That((state.State, state.WindowNumber, state.Since), Is.EqualTo(("returned", (int?)sentBy, Time.GetUtcNow())));
        Assert.That(await Read(second), Is.EqualTo(new WindowReport(second, "settled", Operator, Now, Time.GetUtcNow(), Time.GetUtcNow(), 0, 1, 0)));
        Assert.That(meter.Counted, Is.EqualTo(new[] { ("bookings.booked", 1L, "return"), ("windows.settled", 1L, (string?)null) }));
        Assert.That(host.Logs.Entries.Select(entry => entry.Message), Has.One.EqualTo($"Booked the credit that sends the payment {paymentId} back, in the settlement window {second}."));

        await Tick(host, times: 2);
        Assert.That((await TheOne()).States.Single().State, Is.EqualTo("returned"));
        Assert.That(CreditsAsked, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_payment_is_returned_only_at_the_tick_at_which_the_backend_books()
    {
        var (paymentId, _, host) = await Sent();
        await Return(NewRequest(), paymentId);
        await AskForWindow();
        Backend.Answer = new BookingAnswer.TryAgainLater("the canned backend is out of reach");
        await Tick(host, times: 2);
        Assert.That(((await TheOne()).States.Single().State, (await Credit()).Clearing.State), Is.EqualTo(("sent", "settling")));
        Assert.That(host.Logs.Entries.Where(entry => entry.Level == LogLevel.Warning).Select(entry => entry.Message), Has.Exactly(2).Contains(paymentId));

        Backend.Answer = new BookingAnswer.Booked();
        await Tick(host);

        Assert.That(((await TheOne()).States.Single().State, (await Credit()).Clearing.State), Is.EqualTo(("returned", "booked")));
        Assert.That(CreditsAsked.Select(asked => asked.Reference).Distinct(), Has.One.Items);
    }

    [Test]
    public async Task The_answer_of_the_instruction_stands_after_the_payment_came_back()
    {
        var (paymentId, _, host) = await Sent();
        var instruction = (await TheOne()).Record.Content();
        await Return(NewRequest(), paymentId);
        await AskForWindow();
        await Tick(host);

        Assert.That(await Take(instruction), Is.EqualTo(new TakingOutcome.Answered(paymentId, new PaymentAnswer.Accepted())));
    }

    /// <summary>An instruction that a window has sent: its payment id, the window, and the host, which goes on.</summary>
    private async Task<(string PaymentId, int Window, PaymentsHost Host)> Sent()
    {
        await Take(Instruction());
        var number = await AskForWindow();
        var host = await StartClearing();
        var kept = await TheOne();
        Assert.That(kept.States.Single().State, Is.EqualTo("sent"));
        return (kept.Record.PaymentId, number, host);
    }

    private async Task<List<OutwardReturnRecord>> Returns()
    {
        await using var context = Contexts.Create();
        return await context.Returns.AsNoTracking().ToListAsync();
    }

    /// <summary>The credit that sends the one instruction back, and its clearing booking.</summary>
    private async Task<(BookingRecord Booking, ClearingBookingRecord Clearing)> Credit()
    {
        var booking = (await TheOne()).Bookings.Single(row => row.Direction == "credit");
        await using var context = Contexts.Create();
        return (booking, await context.ClearingBookings.AsNoTracking().SingleAsync(row => row.BookingReference == booking.BookingReference));
    }
}
