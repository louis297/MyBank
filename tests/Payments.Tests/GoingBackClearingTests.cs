using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Tests.Support;

namespace MyBank.Payments.Tests;

/// <summary>CH6 R19: a return instruction is sent by a settlement window, and never comes back. Each test on a fresh database.</summary>
public sealed class GoingBackClearingTests : GoingBackFixture
{
    protected override bool OnAFreshDatabase => true;

    [Test]
    public async Task A_window_sends_an_accepted_return_instruction_and_counts_it_with_the_payments_it_sent()
    {
        var inward = await Arrives();
        var (payment, back) = (Instruction(), ReturnFor(inward));
        await Take(payment);
        await SendBack(back, inward);
        var number = await AskForWindow();

        await StartClearing();

        foreach (var instruction in new Domain.Instruction[] { payment, back })
        {
            var state = (await InStore(instruction))!.States.Single();
            Assert.That((state.State, state.WindowNumber), Is.EqualTo(("sent", (int?)number)));
        }

        Assert.That((await Read(number))!.PaymentsSent, Is.EqualTo(2));
    }

    [Test]
    public async Task What_a_return_instruction_sent_is_no_outward_payment_whatever_its_state_and_uses_up_no_request_id()
    {
        var (first, second) = (await Arrives(), await Arrives());
        var (accepted, rejected, payment) = (ReturnFor(first), ReturnFor(second), Instruction());
        await SendBack(accepted, first);
        await SendBack(rejected, found: null);
        await Take(payment);
        var (id, request) = (await PaymentIdOf(accepted), NewRequest());

        Assert.That(await Return(request, await PaymentIdOf(rejected)), Is.EqualTo(new ReturnOutcome.NotAnOutwardPayment()), "rejected");
        Assert.That(await Return(request, id), Is.EqualTo(new ReturnOutcome.NotAnOutwardPayment()), "accepted");
        await AskForWindow();
        await StartClearing();
        Assert.That((await InStore(accepted))!.States.Single().State, Is.EqualTo("sent"));
        Assert.That(await Return(request, id), Is.EqualTo(new ReturnOutcome.NotAnOutwardPayment()), "sent");
        Assert.That((await InStore(accepted))!.Bookings, Has.Count.EqualTo(1));

        Assert.That(await Return(request, await PaymentIdOf(payment)), Is.EqualTo(new ReturnOutcome.Recorded()));
    }

    [Test]
    public async Task Clearing_asks_the_backend_for_no_return_debit()
    {
        var (asked, refused) = (await Arrives(), await Arrives());
        Backend.Answer = OutOfReach;
        await SendBack(ReturnFor(asked), asked);
        Backend.Answer = Refused;
        await SendBack(ReturnFor(refused), refused);
        Backend.Answer = Booked;
        var before = Backend.Asked.Count;
        await Injected();
        await AskForWindow();

        await StartClearing();

        Assert.That(Backend.Asked.Skip(before).Select(booking => booking.Direction), Is.EqualTo(new[] { Direction.Credit }));
    }

    [Test]
    public async Task An_inward_payment_is_recalled_only_when_its_credit_is_booked_and_a_no_uses_up_no_request_id()
    {
        var inward = await Injected();
        var request = NewRequest();
        Assert.That(await Recall(request, inward.Id), Is.EqualTo(new RecallOutcome.NotArrived("waiting")));
        await AskForWindow();
        Backend.Answer = OutOfReach;
        var host = await StartClearing();
        Assert.That(await Recall(request, inward.Id), Is.EqualTo(new RecallOutcome.NotArrived("settling")));
        Assert.That((await InStore(inward)).Recall, Is.Null);

        Backend.Answer = Booked;
        await Tick(host);

        Assert.That(await Recall(request, inward.Id), Is.EqualTo(new RecallOutcome.Recalled()));
    }
}
